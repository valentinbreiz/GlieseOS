using System;
using System.Collections.Generic;
using System.IO;
using Aura.UI.Screens;
using GlieseOS.Apps;
using GlieseOS.Shell.Phone.Screens;

namespace GlieseOS.Shell.Watch;

/// <summary>
/// An app on the watch: the screen its layout file gives it, and the code that answers its
/// events: a WebAssembly module of GlieseOS's (<see cref="Module"/>), or a class of the watch,
/// which names what it answers (<see cref="On"/>). Both reach the elements of the screen by the
/// ids the layout gives them.
/// </summary>
internal sealed class AppHost
{
    private readonly Dictionary<string, Action> _handlers = [];

    /// <summary>The app's screen, which the UI kit builds from its layout file.</summary>
    public ScreenLayout Screen { get; }

    /// <summary>The app's module, null for an app that is a class of the watch.</summary>
    public WasmApp? Module { get; set; }

    /// <summary>The app's name, for the log.</summary>
    public string Name { get; }

    /// <summary>The width and the height of the watch's panel.</summary>
    public int PanelSize { get; }

    /// <summary>What the app's code wants called at each pass while its screen is shown, null for nothing.</summary>
    public Action? Passed { get; set; }

    /// <summary>What the app's code wants called when the minute changes, null for nothing.</summary>
    public Action? MinuteChanged { get; set; }

    /// <summary>What the app's code wants called when the watch's place on its network changes, null for nothing.</summary>
    public Action? NetworkChanged { get; set; }

    /// <summary>What the app's code wants called at each reading of the watch's battery, null for nothing.</summary>
    public Action? BatteryChanged { get; set; }

    /// <param name="file">The name of the layout file, for a message.</param>
    /// <param name="xml">The file's text.</param>
    /// <exception cref="InvalidDataException">The file is wrong, or has an element the watch does not draw.</exception>
    public AppHost(string name, int panelSize, string file, string xml)
    {
        Name = name;
        PanelSize = panelSize;
        Screen = ScreenLayout.Parse(file, xml, panelSize);
        Screen.Event = Raise;
        Screen.Answers = Answers;
    }

    /// <summary>The element with that id in the layout.</summary>
    /// <exception cref="InvalidOperationException">The layout has none.</exception>
    public ScreenElement Find(string id)
    {
        return Screen.Find(id) ?? throw new InvalidOperationException($"The layout of {Name} has no element with the id '{id}'.");
    }

    /// <summary>Has that code called when the layout raises that event.</summary>
    public void On(string name, Action handler)
    {
        _handlers[name] = handler;
    }

    /// <summary>Leaves the app's screen for the one it was opened from.</summary>
    public void Leave()
    {
        Screen.Leave();
    }

    /// <summary>Writes a line of the app's in the kernel's log.</summary>
    public void Log(string text)
    {
        AppLog.Write(Name, text);
    }

    /// <summary>Calls the app's code for an event of its layout.</summary>
    public void Raise(string name)
    {
        if (Module is not null)
        {
            Module.Raise(name);
        }
        else if (_handlers.TryGetValue(name, out Action? handler))
        {
            handler();
        }
        else
        {
            Log($"no code answers '{name}'");
        }
    }

    /// <summary>Whether the app's code answers an event: Back leaves the app when it does not.</summary>
    private bool Answers(string name)
    {
        return _handlers.ContainsKey(name) || (Module is not null && Module.HasAction(name));
    }
}
