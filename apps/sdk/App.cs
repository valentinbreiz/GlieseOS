// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;
using System.Collections.Generic;

namespace GlieseOS.Sdk;

/// <summary>
/// The app itself: the elements of its screen, its events, its timers and its lines in the
/// log. Every app has it; it is the "app" interface of the system.
/// <para>
/// An app's code draws nothing and never runs on its own. The system draws the app's layout
/// file and calls the Start method of the app's Program class, once. After that it calls what
/// the app asked for with <see cref="On" /> and <see cref="Every" />. Each call should return
/// soon: the phone waits for it.
/// </para>
/// <para>
/// A call the system cannot make sense of (an id the layout does not have, a property an
/// element does not have) stops the app, with the reason on its screen and in the log. So
/// does an exception the app's code does not catch.
/// </para>
/// </summary>
public static class App
{
    /// <summary>What the system runs by number: an action's number is its place here.</summary>
    private static readonly List<Action> s_actions = [];

    /// <summary>
    /// The path of the file the system gave the app to open last, from the root of the phone's
    /// volume, empty until it gives one. Another app asked for it with
    /// <see cref="Storage.Open" />, because the app's package.xml names the ending of the file's
    /// name (&lt;Opens ending="txt" /&gt;), and the system raised the event the app's Screen names
    /// for it (onOpen="open"). Reading the file needs the "storage" interface.
    /// </summary>
    public static string OpenedFile => AppImports.OpenedFile();

    /// <summary>
    /// A text the system keeps for the app, 4096 bytes of UTF-8 at most, empty until the app
    /// sets one. An app that ends loses all it had: started again, it finds the text here. The
    /// system keeps it until it restarts, or the app's package is removed.
    /// </summary>
    public static string Kept
    {
        get => AppImports.Kept();
        set => AppImports.Keep(value);
    }

    /// <summary>The element with that id in the layout. An id the layout does not have stops the app.</summary>
    public static Element Find(string id)
    {
        return new Element(AppImports.Find(id));
    }

    /// <summary>Runs an action each time the layout raises that event (onClick="endTask").</summary>
    public static void On(string name, Action action)
    {
        AppImports.On(name, Add(action));
    }

    /// <summary>
    /// Runs an action every that many milliseconds, the first time one period from now, while
    /// the app is on the screen.
    /// </summary>
    public static void Every(int milliseconds, Action action)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(milliseconds);
        AppImports.Every((uint)milliseconds, Add(action));
    }

    /// <summary>
    /// Leaves the app's screen for the one it was opened from, once the action that asked
    /// returns, and the app ends: opened again, it starts from Start. It is what Back does
    /// on the app's main page. An app whose layout names an event for Back (onBack="back"
    /// on its Screen) is the one that leaves its screen: Back runs that event and nothing
    /// else.
    /// </summary>
    public static void Leave()
    {
        AppImports.Leave();
    }

    /// <summary>Writes a line to the system's log, after the app's name.</summary>
    public static void Log(string text)
    {
        AppImports.Log(text);
    }

    /// <summary>Runs the action the system names. A number the app never gave is not run.</summary>
    internal static void Run(uint action)
    {
        if (action < (uint)s_actions.Count)
        {
            s_actions[(int)action]();
        }
    }

    private static uint Add(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        s_actions.Add(action);
        return (uint)(s_actions.Count - 1);
    }
}
