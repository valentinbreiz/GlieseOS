using System;
using System.Collections.Generic;
using System.IO;
using Aura.UI.Screens;

namespace GlieseOS.Apps;

/// <summary>
/// An app's screen, which its layout file gives, and the code that answers its events: a
/// package's WebAssembly module (<see cref="Module"/>), or a class of the shell, which names
/// what it answers (<see cref="On"/>): the list of the apps, or what rings. Both reach the elements of the screen by the ids the
/// layout gives them. A shell puts the screen on its panel.
/// </summary>
internal sealed class AppHost
{
    private readonly Dictionary<string, Action> _handlers = [];

    /// <summary>The app's screen, which the UI kit builds from its layout file.</summary>
    public ScreenLayout Screen { get; }

    /// <summary>The app's module, null for a screen of the shell's.</summary>
    public WasmApp? Module { get; set; }

    /// <summary>The app's name, for the log.</summary>
    public string Name { get; }

    /// <param name="width">The width a component spans: the watch's panel, or a phone's between its margins.</param>
    /// <param name="file">The name of the layout file, for a message.</param>
    /// <param name="xml">The file's text.</param>
    /// <exception cref="InvalidDataException">The file is wrong, or has an element the kit does not draw.</exception>
    public AppHost(string name, int width, string file, string xml)
    {
        Name = name;
        Screen = ScreenLayout.Parse(file, xml, width);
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
