// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;
using System.Diagnostics;
using System.IO;
using Aura.UI.Components;
using Aura.UI.Layout;
using Aura.UI.Touch;
using Aura.UI.Touch.Layout;
using Cosmos.Kernel.System.Diagnostics;
using PegasiOS.Apps;
using PegasiOS.Apps.Interfaces;
using PegasiOS.Shell.Layout;
using PegasiOS.Wasm;
using PegasiOS.Wasm4;

namespace PegasiOS.Shell.Screens;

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
/// While a dialog of the app's layout is open, the screen shows a layer with it and nothing
/// else takes the finger. Back leaves the dialog first, then hides the keyboard, then is the
/// app's when its layout names an event for it, and otherwise leaves the screen and ends the
/// app, as the app's own leave does.
/// </para>
/// <para>
/// While a text area of the layout edits, the keyboard is at the screen's bottom, on the
/// navigation bar, as a dialog's is: the layout is placed above it, its CommandBar with it,
/// and the text area is shorter.
/// </para>
/// </summary>
internal sealed class AppScreen : Screen
{
    /// <summary>The most lines the reason an app is not running takes on the screen. The log has all of it.</summary>
    private const int NoticeLines = 4;

    private readonly IWasmEngine _engine = WasmEngines.Create();

    private ScreenLayout? _layout;
    private WasmApp? _app;

    /// <summary>The title at the top of the app's screen: the layout's, or the one of the page it shows.</summary>
    private ScaledLabel? _title;

    /// <summary>What shows the layout's dialogs over the screen, null for a layout that has none.</summary>
    private DialogLayer? _dialogs;

    /// <summary>The keyboard the text areas of the layout type with, null for a layout that has none.</summary>
    private TouchKeyboard? _keyboard;

    /// <summary>
    /// True once the screen tried to load its app, until the app is unloaded: a failed load is
    /// not tried again on every pass.
    /// </summary>
    private bool _loaded;

    /// <summary>The app asked for its own end while its code ran: it goes once that code returned.</summary>
    private bool _ending;

    /// <summary>The screen says that the app is opening: its code is read in the next pass.</summary>
    private bool _opening;

    /// <summary>The file the system gives the app to open once it is loaded, null for none.</summary>
    private string? _fileToOpen;

    /// <summary>The package the app is of.</summary>
    public AppPackage Package { get; }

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
            Log.WriteString("[PegasiOS] app ");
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
    }

    /// <summary>
    /// The components take the finger, and their events run the app's code. While a dialog is
    /// open, it is the only one that does.
    /// </summary>
    public override void Update()
    {
        DialogLayer? dialogs = _dialogs;
        if (dialogs?.Open is null)
        {
            base.Update();
        }
        else
        {
            dialogs.Update();
        }

        Settle();
    }

    /// <summary>While a dialog is open, only its layer is drawn again: what changes under it shows when it closes.</summary>
    public override bool RefreshDirty()
    {
        DialogLayer? dialogs = _dialogs;
        if (dialogs?.Open is null)
        {
            return base.RefreshDirty();
        }

        bool dirty = IsDirty() || ForceDirty;
        dirty |= dialogs.RefreshDirty();
        if (dirty)
        {
            MarkDirty();
        }

        return dirty;
    }

    public override void Draw()
    {
        DialogLayer? dialogs = _dialogs;
        if (dialogs?.Open is null)
        {
            base.Draw();
            return;
        }

        // The layer covers the screen, with the screen as it was when the dialog opened.
        dialogs.Draw(this);
        dialogs.MarkCleaned();
    }

    /// <summary>
    /// Back leaves the dialog that is open, then hides the keyboard of a text area. With
    /// neither, it runs the app's code when the layout names an event for it and the app
    /// answers it: the app then leaves its screen itself.
    /// </summary>
    public override bool TakesBack()
    {
        WasmApp? app = _app;
        ScreenLayout? layout = _layout;
        if (app is null || layout is null)
        {
            return false;
        }

        bool taken = layout.TakeBack();
        Settle();
        return taken;
    }

    public override void Tick(DateTime now)
    {
        if (!_loaded)
        {
            if (!Package.IsValidated && !_opening)
            {
                // Reading the code will take seconds: a frame says so first.
                _opening = true;
                Add(new TouchLabel($"Opening {Package.DisplayName}...", LabelKind.Dim, false, ContentWidth), Alignment.Start);
                Arrange();
                return;
            }

            if (_opening)
            {
                _opening = false;
                RemoveComponents();
            }

            _loaded = true;
            Load();
            return;
        }

        if (_app is not null)
        {
            _app.Tick(Stopwatch.GetTimestamp() * 1000 / Stopwatch.Frequency);
            Settle();
        }
    }

    /// <summary>
    /// Does what the app's code asked for or caused while it ran, once it has returned: the
    /// app stopped, the app asked for its own end, a component wants another size, a dialog was
    /// opened or closed, or the app asked to leave its screen.
    /// </summary>
    private void Settle()
    {
        WasmApp? app = _app;
        ScreenLayout? layout = _layout;
        if (app is null || layout is null)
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
            // The page shown may be another, with a title of its own.
            bool retitled = false;
            if (_title is ScaledLabel title && title.Text != layout.ShownTitle)
            {
                title.Text = layout.ShownTitle;
                retitled = true;
            }

            // A tap on a text area, or Back, shows or hides the keyboard.
            bool keyboard = ShowKeyboard(layout);
            if (keyboard || retitled || layout.ChangedSincePlaced())
            {
                Place(layout);
            }

            ShowDialogs(layout);
            if (layout.LeaveRequested)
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
        ScreenLayout? layout = _layout;
        if (path is null || app is null || layout is null)
        {
            return;
        }

        _fileToOpen = null;
        Log.WriteString("[PegasiOS] app ");
        Log.WriteString(Package.Name);
        Log.WriteString(": opens ");
        Log.WriteString(path);
        Log.WriteString("\n");

        app.Open(path, layout.OpenEvent);
        Settle();
    }

    /// <summary>Puts the layer over the screen with the dialog the layout has open, or takes it off.</summary>
    private void ShowDialogs(ScreenLayout layout)
    {
        DialogLayer? dialogs = _dialogs;
        Dialog? wanted = layout.OpenDialog;
        if (dialogs is null || ReferenceEquals(wanted, dialogs.Open))
        {
            return;
        }

        dialogs.Hide();
        if (wanted is not null)
        {
            // A dialog brings its own keyboard: a text area that edits stops first, and the
            // screen's keyboard goes.
            layout.StopEditing();
            if (ShowKeyboard(layout))
            {
                Place(layout);
            }

            // The screen as it is now, without the layer, for the layer to dim.
            base.Draw();
            dialogs.Show(wanted, GetBuffer());
        }

        MarkDirty();
    }

    /// <summary>Shows the keyboard while a text area of the layout edits, and hides it otherwise.</summary>
    /// <returns>True when it was shown or hidden: the layout is to be placed again.</returns>
    private bool ShowKeyboard(ScreenLayout layout)
    {
        TouchKeyboard? keyboard = _keyboard;
        bool wanted = layout.IsEditing;
        if (keyboard is null || keyboard.Visible == wanted)
        {
            return false;
        }

        keyboard.Visible = wanted;
        MarkDirty();
        return true;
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
                Log.WriteString("[PegasiOS] app ");
                Log.WriteString(Package.Name);
                Log.WriteString(": validated in ");
                Log.WriteNumber(milliseconds);
                Log.WriteString(" ms\n");
            }

            start = Stopwatch.GetTimestamp();
            WasmApp app = new(_engine, module, layout, Package.Interfaces, Shell.Services, WriteLine);
            milliseconds = (Stopwatch.GetTimestamp() - start) * 1000 / Stopwatch.Frequency;

            // The app is whole: its layout goes on the screen, and its dialogs over it. The
            // keyboard of its text areas, at the bottom, is updated before them: a key tapped
            // reaches the text in the same pass.
            _title = AddTitle(layout.ShownTitle);
            if (layout.HasTextArea)
            {
                _keyboard = new TouchKeyboard(0, Height - TouchKeyboard.BoardHeight, Width);
                _keyboard.Visible = false;
                AddChild(_keyboard);
                layout.UseKeyboard(_keyboard);
            }

            foreach (Component component in layout.Components)
            {
                AddChild(component);
            }

            foreach (LayoutNode node in layout.Nodes)
            {
                AddNode(node);
            }

            if (layout.Dialogs.Count > 0)
            {
                _dialogs = new DialogLayer(Width, Height, layout.Dialogs);
                AddChild(_dialogs);
            }

            Place(layout);

            _layout = layout;
            _app = app;
            layout.Event = app.Raise;
            layout.Answers = app.HasAction;
            Process = Shell.Processes.Start(layout.Title, End, Show);
            Shell.Processes.Foreground = Process;

            Log.WriteString("[PegasiOS] app ");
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
                Log.WriteString("[PegasiOS] app ");
                Log.WriteString(Package.Name);
                Log.WriteString(": started in ");
                Log.WriteNumber(milliseconds);
                Log.WriteString(" ms\n");
            }

            // What the app's start showed, hid or opened is in place for the first picture.
            Settle();
            GiveFile();
        }
        catch (Exception ex)
        {
            // A missing file, a wrong layout, a cartridge that was not loaded, an interface
            // the system does not have, a module that is not valid or imports what its package
            // was not granted. A layout that was built and never reached the screen is freed.
            if (_layout is null)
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

        Log.WriteString("[PegasiOS] app ");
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

    private void Show()
    {
        Shell.Open(this);
    }

    /// <summary>Ends the app for good, with the reason on the screen and in the log. Its last picture stays.</summary>
    private void Stop(string what, string reason)
    {
        _app = null;
        _ending = false;
        _dialogs?.Hide();
        _layout?.StopEditing();
        _keyboard?.Visible = false;
        EndProcess();

        Log.WriteString("[PegasiOS] app ");
        Log.WriteString(Package.Name);
        Log.WriteString(": ");
        Log.WriteString(what);
        Log.WriteString(reason);
        Log.WriteString("\n");

        Add(new TouchLabel(what + reason, LabelKind.Dim, true, ContentWidth) { MaxLines = NoticeLines }, Alignment.Start);
        Arrange();
    }

    /// <summary>Drops the app and its components: the screen is as before it was first opened.</summary>
    private void Unload()
    {
        _app = null;
        _layout = null;
        _title = null;
        _dialogs = null;
        _keyboard = null;
        _loaded = false;
        _ending = false;
        _opening = false;
        EndProcess();
        RemoveComponents();
    }

    private void EndProcess()
    {
        if (Process is not null)
        {
            Shell.Processes.Remove(Process);
            Process = null;
        }
    }

    /// <summary>Places the layout, above the keyboard while it is shown.</summary>
    private void Place(ScreenLayout layout)
    {
        Arrange(_keyboard is { Visible: true } ? TouchKeyboard.BoardHeight : 0);
        layout.MarkPlaced();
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
