// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;
using System.Collections.Generic;
using Aura.UI.Screens;
using GlieseOS.Apps.Abi;
using GlieseOS.Apps.Interfaces;
using GlieseOS.Wasm;

namespace GlieseOS.Apps;

/// <summary>
/// An app whose code is a WebAssembly module, loaded. The module reaches nothing but what it
/// imports: the "app" interface, which every app has (<see cref="AppInterface"/>: the elements
/// of its own layout, its events, its timers, the log), and the interfaces of the system its
/// package was granted (<see cref="InterfaceFactory"/>). It draws nothing and never runs on
/// its own: the kernel calls it, once to start, then for each event of the layout and each
/// timer the app asked for, and each call returns.
/// <para>
/// The module carries its own runtime and its own memory, which the kernel holds to
/// <see cref="MaxMemoryPages"/>, and each call into it to <see cref="CallBudget"/>: an app
/// that takes too much of either stops, and the device goes on. What crosses the border is
/// laid out as <see cref="AppAbi"/> says.
/// </para>
/// </summary>
internal sealed class WasmApp
{
    /// <summary>The most memory an app may have, in pages of 64 KiB: 4 MiB.</summary>
    public const int MaxMemoryPages = 64;

    /// <summary>
    /// The most instructions one call into an app may run. The Task Manager's longest, a
    /// refresh in which its collector runs, is a tenth of it.
    /// </summary>
    public const long CallBudget = 20_000_000;

    private static readonly WasmLoadOptions s_options = new()
    {
        OwnMemory = AppAbi.Memory,
        MaxMemoryPages = MaxMemoryPages,
        CallsBack = true,
        CallBudget = CallBudget
    };

    private readonly Action<string> _log;
    private readonly IWasmInstance _instance;

    /// <summary>Writes what a function of an interface returns into the app's memory.</summary>
    private readonly AppWriter _writer = new();

    /// <summary>The "app" interface, with what the app asked for through it: its actions, its timers.</summary>
    private readonly AppInterface _interface;

    /// <summary>Whether the module exports a post-return function, for each function called.</summary>
    private readonly Dictionary<string, bool> _postReturns = [];

    /// <summary>Why the app stopped, null while it runs. A stopped app is not called again.</summary>
    public string? Fault { get; private set; }

    /// <summary>True while a function of the module runs: the app cannot be unloaded then.</summary>
    public bool IsCalling { get; private set; }

    /// <param name="engine">What runs the module.</param>
    /// <param name="module">The app's .wasm file.</param>
    /// <param name="screen">The app's screen.</param>
    /// <param name="interfaces">The names of the interfaces of the system the app was granted.</param>
    /// <param name="services">What of the device the interfaces of the system work on.</param>
    /// <param name="log">Writes a line of the app to the kernel's log.</param>
    /// <param name="kept">What the system keeps for the app while it is closed.</param>
    /// <exception cref="WasmException">
    /// The module is not valid, imports a function no interface it was granted has, starts with
    /// more memory than an app may have, or its runtime failed to set itself up.
    /// </exception>
    /// <exception cref="System.IO.InvalidDataException">The system has no interface of one of those names.</exception>
    /// <remarks>
    /// The device's parts come in one object, so that every argument is in a register. With
    /// <c>this</c>, a ninth argument goes on the stack, and on ARM64 Cosmos 3.0.101 returns to
    /// a wrong address from a method that makes such a call and catches an exception, as the
    /// screen that loads an app does. 3.0.109 no longer shows it. docs/app-architecture.md, "On
    /// Cosmos 3.0.109", has what was measured.
    /// </remarks>
    public WasmApp(IWasmEngine engine, WasmModule module, IScreen screen, IReadOnlyList<string> interfaces, SystemServices services, Action<string> log, KeptText kept)
    {
        _log = log;
        _interface = new AppInterface(screen, _writer, log, kept, Raise);

        WasmImports[] imports = new WasmImports[interfaces.Count + 1];
        imports[0] = _interface.CreateImports();
        for (int i = 0; i < interfaces.Count; i++)
        {
            imports[i + 1] = InterfaceFactory.Create(interfaces[i], services, _writer, _interface.Element);
        }

        _instance = engine.Instantiate(module, s_options, imports);
        _writer.Bind(_instance);
        _instance.Call(AppAbi.Initialize);
    }

    /// <summary>Runs the app's start: it fills the screen and asks for its events and its timers.</summary>
    public void Start()
    {
        Call(AppAbi.Start);
    }

    /// <summary>
    /// Runs the action the app asked for an event of the layout (onClick="endTask"). An event
    /// the app asked nothing for is written to the log, and the app goes on.
    /// </summary>
    public void Raise(string name)
    {
        if (Fault is not null)
        {
            return;
        }

        if (!_interface.TryGetAction(name, out int action))
        {
            _log($"the event '{name}' has no action");
            return;
        }

        Call(AppAbi.Run, action);
    }

    /// <summary>
    /// The system gives the app a file to open: the app reads its path with "opened-file", and
    /// the action it asked for the layout's event of it runs.
    /// </summary>
    /// <param name="path">The file's path on the device's volume.</param>
    /// <param name="openEvent">The event the layout names for it (onOpen), null for none: the app then only has the path.</param>
    public void Open(string path, string? openEvent)
    {
        _interface.OpenedFile = path;
        if (openEvent is not null && HasAction(openEvent))
        {
            Raise(openEvent);
        }
    }

    /// <summary>
    /// The app's screen is shown again, after another one was in its place: the action the app
    /// asked for the layout's event of it runs.
    /// </summary>
    /// <param name="showEvent">The event the layout names for it (onShow), null for none.</param>
    public void ShownAgain(string? showEvent)
    {
        if (showEvent is not null && HasAction(showEvent))
        {
            Raise(showEvent);
        }
    }

    /// <summary>Whether the app asked for an action when the layout raises that event.</summary>
    public bool HasAction(string name)
    {
        return Fault is null && _interface.TryGetAction(name, out _);
    }

    /// <summary>
    /// Runs the timers that are due. The kernel calls it on each pass while the app is on the
    /// screen: a timer that came due several times while the app waited runs once.
    /// </summary>
    /// <param name="milliseconds">The time now, on a clock that only grows.</param>
    public void Tick(long milliseconds)
    {
        // By index: a timer's action may ask for another timer.
        IReadOnlyList<AppTimer> timers = _interface.Timers;
        for (int i = 0; i < timers.Count && Fault is null; i++)
        {
            AppTimer timer = timers[i];
            if (timer.Due < 0)
            {
                timer.Due = milliseconds + timer.Interval;
            }
            else if (milliseconds >= timer.Due)
            {
                timer.Due = milliseconds + timer.Interval;
                Call(AppAbi.Run, timer.Action);
            }
        }
    }

    private void Call(string function, params ReadOnlySpan<int> arguments)
    {
        if (Fault is not null)
        {
            return;
        }

        IsCalling = true;
        try
        {
            _instance.Call(function, arguments);
            if (HasPostReturn(function))
            {
                _instance.Call(function + AppAbi.PostReturnSuffix);
            }
        }
        catch (WasmException ex)
        {
            // A trap, an exception the app did not catch, a call past its budget, or a call
            // one of the host's functions refused: the message says which, after the name of
            // the world's function that was running ("run: app.set-text: ...").
            Fault = ex.Message.StartsWith(AppAbi.ExportPrefix, StringComparison.Ordinal) ? ex.Message[AppAbi.ExportPrefix.Length..] : ex.Message;
        }
        finally
        {
            IsCalling = false;
        }
    }

    private bool HasPostReturn(string function)
    {
        if (!_postReturns.TryGetValue(function, out bool exported))
        {
            exported = _instance.Exports(function + AppAbi.PostReturnSuffix);
            _postReturns[function] = exported;
        }

        return exported;
    }
}
