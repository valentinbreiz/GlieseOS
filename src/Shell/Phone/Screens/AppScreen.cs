// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;
using System.Diagnostics;
using System.IO;
using Aura.UI.Screens;
using Cosmos.Kernel.System.Diagnostics;
using GlieseOS.Apps;
using GlieseOS.Apps.Interfaces;
using GlieseOS.Shell.Phone.Layout;
using GlieseOS.Wasm;
using GlieseOS.Wasm4;

namespace GlieseOS.Shell.Phone.Screens;

/// <summary>
/// An app of a package, on the screen: the system draws its layout, and its code, a
/// WebAssembly module, answers the layout's events and its own timers. The app is loaded when
/// its screen is first opened, runs while the screen is shown and waits where it was while
/// another one is, after Home for one. Back from its main page ends it. It is a process the
/// Task Manager lists, and can end.
/// <para>
/// The code of a package that was installed is validated the first time it is read since the
/// kernel started, which makes the opening wait: the screen says that the app is opening
/// first, in a frame of its own.
/// </para>
/// <para>
/// An app whose code stops (a trap, a call the system refused) keeps its last picture, with
/// the reason under it: the shell goes on. Opening it again starts it again.
/// </para>
/// <para>
/// The kit's view (<see cref="PhoneView"/>) shows the layout, its dialogs and the keyboard, and
/// gives Back to the first of them that takes it. When none does, the shell leaves the screen
/// and the app ends, as the app's own leave does.
/// </para>
/// </summary>
internal sealed class AppScreen : Screen
{

    private readonly IWasmEngine _engine = WasmEngines.Create();

    private WasmApp? _app;

    /// <summary>
    /// True once the screen tried to load its app, until the app is unloaded: a failed load is
    /// not tried again on every pass.
    /// </summary>
    private bool _loaded;

    /// <summary>The app asked for its own end while its code ran: it goes once that code returned.</summary>
    private bool _ending;

    /// <summary>The screen says that the app is opening: its code is read in the next pass.</summary>
    private bool _opening;

    /// <summary>The screen of an app that is loaded was shown again: its code is told in the next pass.</summary>
    private bool _shownAgain;

    /// <summary>The screen has its picture: it is made when the screen is first opened, and stays when the app ends.</summary>
    private bool _hasPicture;

    /// <summary>The file the system gives the app to open once it is loaded, null for none.</summary>
    private string? _fileToOpen;

    /// <summary>The package the app is of.</summary>
    public AppPackage Package { get; }

    /// <summary>The memory of the screen's picture, in bytes.</summary>
    private long PictureBytes => (long)Width * Height * sizeof(int);

    public AppScreen(PhoneShell shell, AppPackage package) : base(shell, package.DisplayName)
    {
        Package = package;
    }

    /// <summary>The app's package left the phone: the app ends, and its screen is freed.</summary>
    public void Retire()
    {
        Unload();
        Shell.Close(this);
        Dispose();
        if (_hasPicture)
        {
            Shell.Processes.SetAside(-PictureBytes);
        }
    }

    /// <summary>
    /// Gives the app a file to open, at once when it is loaded and once it is otherwise: the
    /// screen is the one shown by then.
    /// </summary>
    /// <param name="path">The file's path on the phone's volume.</param>
    public void OpenFile(string path)
    {
        _fileToOpen = path;
        GiveFile();
    }

    /// <summary>
    /// Back left the app's main page: the app ends, and starts afresh the next time its
    /// screen is opened.
    /// </summary>
    public override void Left()
    {
        if (Process is not null)
        {
            Log.WriteString("[GlieseOS] app ");
            Log.WriteString(Package.Name);
            Log.WriteString(": ended by Back\n");
        }

        Unload();
    }

    /// <summary>An app that stopped, or could not be loaded, is tried again when its screen is opened again.</summary>
    public override void Shown()
    {
        if (_loaded && _app is null)
        {
            Unload();
        }

        _shownAgain = _app is not null;
    }

    public override void Tick(DateTime now)
    {
        if (!_loaded)
        {
            if (!_hasPicture)
            {
                GetBuffer();
                Shell.Processes.SetAside(PictureBytes);
                _hasPicture = true;
            }

            if (!Package.IsValidated && !_opening)
            {
                // Reading the code will take seconds: a frame says so first.
                _opening = true;
                ShowNotice($"Opening {Package.DisplayName}...");
                return;
            }

            if (_opening)
            {
                _opening = false;
                RemoveAll();
            }

            _loaded = true;
            Load();
            return;
        }

        if (_app is not null)
        {
            if (_shownAgain)
            {
                _shownAgain = false;
                _app.ShownAgain(Screen?.ShowEvent);
            }

            _app.Tick(Stopwatch.GetTimestamp() * 1000 / Stopwatch.Frequency);
            Refresh();
        }
    }

    /// <summary>
    /// Does what the app's code asked for or caused while it ran, once it has returned: the app
    /// stopped, asked for its own end, changed what its screen shows, or asked to leave it.
    /// </summary>
    public override void Refresh()
    {
        if (_app is not WasmApp app)
        {
            return;
        }

        if (app.Fault is not null)
        {
            Stop("Stopped: ", app.Fault);
        }
        else if (_ending)
        {
            Unload();
            Shell.Close(this);
        }
        else
        {
            base.Refresh();
            if (Screen is ScreenLayout { LeaveRequested: true } layout)
            {
                layout.LeaveRequested = false;
                Shell.Leave(this);
            }
        }
    }

    /// <summary>Gives the app the file it has to open, once it is loaded and started. Nothing for none.</summary>
    private void GiveFile()
    {
        string? path = _fileToOpen;
        WasmApp? app = _app;
        ScreenLayout? layout = Screen;
        if (path is null || app is null || layout is null)
        {
            return;
        }

        _fileToOpen = null;
        Log.WriteString("[GlieseOS] app ");
        Log.WriteString(Package.Name);
        Log.WriteString(": opens ");
        Log.WriteString(path);
        Log.WriteString("\n");

        app.Open(path, layout.OpenEvent);
        Refresh();
    }

    private void Load()
    {
        ScreenLayout? layout = null;
        try
        {
            layout = ScreenLayout.Parse(Package.Layout, Package.ReadLayout(), ContentWidth, new GameElements(LoadCartridge).Build);

            // The code of an installed package is validated here, the first time it is read.
            bool validated = Package.IsValidated;
            long start = Stopwatch.GetTimestamp();
            WasmModule module = Package.ReadModule();
            long milliseconds = (Stopwatch.GetTimestamp() - start) * 1000 / Stopwatch.Frequency;
            if (!validated)
            {
                Log.WriteString("[GlieseOS] app ");
                Log.WriteString(Package.Name);
                Log.WriteString(": validated in ");
                Log.WriteNumber(milliseconds);
                Log.WriteString(" ms\n");
            }

            start = Stopwatch.GetTimestamp();
            WasmApp app = new(_engine, module, layout, Package.Interfaces, Shell.Services, WriteLine, Package.Kept);
            milliseconds = (Stopwatch.GetTimestamp() - start) * 1000 / Stopwatch.Frequency;

            // The app is whole: its layout goes on the screen.
            Show(layout);
            _app = app;
            layout.Event = app.Raise;
            layout.Answers = app.HasAction;
            Process = Shell.Processes.Start(layout.Title, End, () => Shell.Open(this), PictureBytes);
            Shell.Processes.Foreground = Process;

            Log.WriteString("[GlieseOS] app ");
            Log.WriteString(Package.Name);
            Log.WriteString(": ");
            Log.WriteNumber(module.Bytes.Length);
            Log.WriteString(" bytes, loaded by ");
            Log.WriteString(_engine.Name);
            Log.WriteString(" in ");
            Log.WriteNumber(milliseconds);
            Log.WriteString(" ms\n");

            start = Stopwatch.GetTimestamp();
            app.Start();
            milliseconds = (Stopwatch.GetTimestamp() - start) * 1000 / Stopwatch.Frequency;
            if (app.Fault is null)
            {
                Log.WriteString("[GlieseOS] app ");
                Log.WriteString(Package.Name);
                Log.WriteString(": started in ");
                Log.WriteNumber(milliseconds);
                Log.WriteString(" ms\n");
            }

            // What the app's start showed, hid or opened is in place for the first picture.
            Refresh();
            GiveFile();
        }
        catch (Exception ex)
        {
            // A missing file, a wrong layout, a cartridge that was not loaded, an interface
            // the system does not have, a module that is not valid or imports what its package
            // was not granted. A layout that was built and never reached the screen is freed.
            if (Screen is null)
            {
                layout?.Dispose();
            }

            Stop("Not loaded: ", ex.Message);
        }
    }

    /// <summary>
    /// A WASM-4 console for a Wasm4 of the layout, with a cartridge of the package in it. The
    /// package asks for it as for anything beyond its own elements: with the "wasm4" interface.
    /// </summary>
    /// <exception cref="InvalidDataException">The package does not ask for the interface.</exception>
    /// <exception cref="FileNotFoundException">The package holds no file of that name.</exception>
    /// <exception cref="WasmException">The file is not a cartridge the console can run.</exception>
    private Wasm4Console LoadCartridge(string file)
    {
        if (!Package.Uses(Wasm4Interface.Name))
        {
            throw new InvalidDataException($"the package does not use the interface '{Wasm4Interface.Name}'.");
        }

        WasmModule cartridge = Package.ReadModule(file);
        long start = Stopwatch.GetTimestamp();
        Wasm4Console console = new(_engine, cartridge, WriteLine);
        long milliseconds = (Stopwatch.GetTimestamp() - start) * 1000 / Stopwatch.Frequency;

        Log.WriteString("[GlieseOS] app ");
        Log.WriteString(Package.Name);
        Log.WriteString(": cartridge ");
        Log.WriteString(file);
        Log.WriteString(": ");
        Log.WriteNumber(cartridge.Bytes.Length);
        Log.WriteString(" bytes, loaded by ");
        Log.WriteString(_engine.Name);
        Log.WriteString(" in ");
        Log.WriteNumber(milliseconds);
        Log.WriteString(" ms\n");
        return console;
    }

    /// <summary>Another process, or the app itself, asked for the app's end.</summary>
    private void End()
    {
        if (_app is not null && _app.IsCalling)
        {
            // Its own code is running: the module cannot be dropped under it.
            _ending = true;
            return;
        }

        Unload();
        Shell.Close(this);
    }

    /// <summary>Ends the app for good, with the reason on the screen and in the log. Its last picture stays.</summary>
    private void Stop(string what, string reason)
    {
        _app = null;
        _ending = false;
        EndProcess();

        Log.WriteString("[GlieseOS] app ");
        Log.WriteString(Package.Name);
        Log.WriteString(": ");
        Log.WriteString(what);
        Log.WriteString(reason);
        Log.WriteString("\n");

        ShowNotice(what + reason);
    }

    /// <summary>Drops the app and its components: the screen is as before it was first opened.</summary>
    private void Unload()
    {
        _app = null;
        _loaded = false;
        _ending = false;
        _opening = false;
        EndProcess();
        RemoveAll();
    }

    private void EndProcess()
    {
        if (Process is not null)
        {
            Shell.Processes.Remove(Process);
            Process = null;
        }
    }

    private void WriteLine(string line)
    {
        Log.WriteString("[");
        Log.WriteString(Package.Name);
        Log.WriteString("] ");
        Log.WriteString(line);
        Log.WriteString("\n");
    }
}
