// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;
using System.Collections.Generic;
using System.Diagnostics;
using Aura.UI;
using Aura.UI.Components;
using Aura.UI.Input;
using Aura.UI.Touch;
using Cosmos.Kernel.System.Diagnostics;
using Cosmos.Kernel.System.Graphics;
using Cosmos.Kernel.System.Input;
using GlieseOS.Apps;
using GlieseOS.Apps.Interfaces;
using GlieseOS.Hardware;
using GlieseOS.Network;
using GlieseOS.Packages;
using GlieseOS.Processes;
using GlieseOS.Settings;
using GlieseOS.Shell.Phone.Components;
using GlieseOS.Shell.Phone.Screens;
using GlieseOS.Storage;
using GlieseOS.Timekeeping;
using GlieseOS.Wasm;

namespace GlieseOS.Shell.Phone;

/// <summary>
/// The phone's interface: the status bar, the screen shown and the navigation bar, each a root
/// component of the UI kit, and the history of screens Back walks. The kernel calls Update once
/// per pass and Draw when Update says the picture changed. The shell also keeps the phone's
/// processes, and counts for each app the time the screen shown takes.
/// <para>
/// A function of the system that takes a while (an install) keeps the loop waiting: it has
/// the shell put the screen on the panel itself, with <see cref="ShowFrame"/>, to show how
/// far it is.
/// </para>
/// <para>
/// Every tile opens a package: the shell has no screen of its own but Home, and the one an
/// alarm or the timer rings on, over whatever is shown, which Home does not answer. The phone's
/// main button held brings up the power menu, a dialog over the screen shown. A package the
/// phone gets or loses while it runs gets or loses its screen and its tile at the end of the
/// pass.
/// </para>
/// </summary>
internal sealed class PhoneShell : IShell
{
    private const int TouchRadius = 22;
    private const int RingThickness = 3;
    private const int PressedRingThickness = 8;

    /// <summary>What the loop waits after a pass that changed nothing, in milliseconds.</summary>
    private const uint UsualWait = 10;

    private readonly Canvas _canvas;
    private readonly StatusBar _statusBar;
    private readonly NavigationBar _navigationBar;
    private readonly PackageManager _packages;
    private readonly HomeScreen _home;

    /// <summary>What rings over the rest, null for nothing.</summary>
    private RingingScreen? _ring;

    /// <summary>
    /// The phone's main button. The kernel has no driver for the Fairphone's, which is behind its
    /// power chip: the middle button of a virtual machine's mouse stands in for it.
    /// </summary>
    private readonly MainButton _button = new();

    /// <summary>The power menu, null while it is not asked for.</summary>
    private PowerScreen? _menu;

    /// <summary>The screen of each package the phone has, in the order of the tiles.</summary>
    private readonly List<AppScreen> _apps = [];

    /// <summary>What <see cref="PackageManager.Revision"/> was when the screens and the tiles were last made.</summary>
    private int _packagesRevision = -1;

    /// <summary>What <see cref="SystemSettings.Revision"/> was when the shell last took the settings.</summary>
    private int _settingsRevision;

    /// <summary>The screens opened, in order; the last one is shown. The home screen is always first.</summary>
    private readonly List<Screen> _history = [];

    private int _minute = -1;

    /// <summary>
    /// Where the pointer is, which stands in for the finger on a machine without a touchscreen.
    /// It is nowhere until the first pass.
    /// </summary>
    private readonly PointerMark _mark = new(-1, -1, TouchRadius, RingThickness, PressedRingThickness, Theme.Colors.Text);

    private bool _drawn;

    public uint IdleWait => Current.IsLate ? 0 : UsualWait;

    /// <summary>At once when another app is shown: the memory of the one that was, or of the one that was loaded, is counted then.</summary>
    public long CollectPeriod => Processes.IsCountDue ? 0 : 2000;

    public bool CanCollect => true;

    public int Width { get; }

    public int Height { get; }

    /// <summary>Where a screen starts, under the status bar.</summary>
    public int ContentTop => StatusBar.BarHeight;

    /// <summary>The height a screen has between the two bars.</summary>
    public int ContentHeight => Height - StatusBar.BarHeight - NavigationBar.BarHeight;

    /// <summary>The phone's processes: the shell, and each app whose code is loaded.</summary>
    public ProcessTable Processes { get; } = new();

    /// <summary>
    /// What the interfaces of the system work on, for the apps that ask for them: the
    /// processes, what the kernel found of the machine, the phone's network, its storage, its
    /// packages.
    /// </summary>
    public SystemServices Services { get; }

    private Screen Current => _history[_history.Count - 1];

    /// <summary>The phone's settings, which the shell takes at the end of each pass they changed in.</summary>
    public SystemSettings Settings { get; }

    private PhoneShell(Canvas canvas, MachineFacts facts, SystemSettings settings, INetwork network, IFileStore storage, PackageManager packages)
    {
        _canvas = canvas;
        _packages = packages;
        Width = canvas.Width;
        Height = canvas.Height;
        Settings = settings;
        Services = new SystemServices(Processes, facts, settings, network, storage, packages, ShowFrame);

        // The skin in the accent the settings have, before any component is drawn.
        ShellSkin.UseAccent(settings.Accent);
        _settingsRevision = settings.Revision;

        _statusBar = new StatusBar(Width);
        _navigationBar = new NavigationBar(Height - NavigationBar.BarHeight, Width)
        {
            Back = Back,
            Home = GoHome
        };
        Gui.BottomInset = NavigationBar.BarHeight;

        _home = new HomeScreen(this);
        _history.Add(_home);
        SyncApps();
        _navigationBar.CanGoBack = false;

        KeyboardInput.Filter = OnKey;
    }

    /// <summary>Starts the kit on the phone's panel, and the shell on the kit, with the phone's packages.</summary>
    public static PhoneShell Start(Canvas canvas, IFileStore storage, SystemSettings settings)
    {
        // The pointer stands in for the finger: it moves over the panel, nowhere else.
        MouseManager.SetScreenSize(canvas.Width, canvas.Height);
        MouseManager.SetPosition(canvas.Width / 2, canvas.Height / 2);

        // The kit starts with its own skin, which its desktop components keep. Its touch
        // components and the shell's own take their frames from the shell's skin, and every
        // component draws its text in the shell's font.
        Gui.Initialize(canvas, ShellFont.Load());
        Gui.Windows.ComposesChangesOnly = true;
        ShellSkin.Load();

        SystemNetwork network = new();

        // The apps: the ones of the image, and the ones installed on the storage. More come
        // from the online repository, which nothing reaches before an app asks.
        PackageRepository repository = new(PackageRepository.DefaultUrl, network);
        PackageManager packages = new(BuiltInPackages.Load(), storage, repository, WasmEngines.Create());
        return new PhoneShell(canvas, MachineFactsReader.Read(canvas), settings, network, storage, packages);
    }

    /// <summary>Shows a screen over the current one. Back returns to the current one.</summary>
    public void Open(Screen screen)
    {
        Screen current = Current;
        if (ReferenceEquals(screen, current))
        {
            return;
        }

        current.Visible = false;

        // A screen is in the history once: opening it again brings it to the end.
        _history.Remove(screen);
        _history.Add(screen);
        Show(screen);
    }

    /// <summary>
    /// Back was pressed: the screen shown does what it has to do of it, and when it has
    /// nothing, the shell leaves it. Nothing on the home screen.
    /// </summary>
    public void Back()
    {
        if (_history.Count > 1 && !Current.TakeBack())
        {
            Leave(Current);
        }
    }

    /// <summary>
    /// Back leaves a screen from its main page, without asking it: the shell returns to the
    /// screen it was opened from, and the screen left is told, so an app ends. Home, or a
    /// screen opened over it, leaves an app where it was. Nothing when the screen is not the
    /// one shown, or is the home screen.
    /// </summary>
    public void Leave(Screen screen)
    {
        if (_history.Count <= 1 || !ReferenceEquals(screen, Current))
        {
            return;
        }

        HideCurrent();
        screen.Left();
        Show(Current);
    }

    /// <summary>
    /// Takes a screen out of the history, for an app that ended: the shell returns to the
    /// screen it was opened from when it is the one shown, else Back will not return to it.
    /// </summary>
    public void Close(Screen screen)
    {
        if (ReferenceEquals(screen, Current))
        {
            if (_history.Count > 1)
            {
                HideCurrent();
                Show(Current);
            }

            return;
        }

        _history.Remove(screen);
        _navigationBar.CanGoBack = _history.Count > 1;
    }

    /// <summary>
    /// Ends a pass of the kernel's loop: what the pass took and the app shown was not charged
    /// is the shell's own time.
    /// </summary>
    /// <param name="busyTicks">How long the pass took in Stopwatch ticks, without the time the loop waited.</param>
    public void EndPass(long busyTicks)
    {
        Processes.EndPass(busyTicks);
    }

    /// <summary>Returns to the home screen, whatever was open.</summary>
    public void GoHome()
    {
        if (_history.Count <= 1)
        {
            return;
        }

        Current.Visible = false;
        _history.RemoveRange(1, _history.Count - 1);
        Show(Current);
    }

    /// <summary>
    /// Takes the pointer and the keys, lets the bars and the screen shown react, and moves the clock.
    /// </summary>
    /// <returns>True when the picture changed and Draw has to run.</returns>
    public bool Update()
    {
        DateTime now = SystemClock.Now;
        Gui.Pointer.Update();
        KeyboardInput.Update();
        _button.Update(MouseManager.MiddleButton, Timekeeper.Milliseconds);
        StepRing();
        StepMenu();

        // The app shown is the one that runs: what its screen takes in a pass, here and when
        // the frame is drawn, is its time.
        Screen shown = Current;
        Processes.Foreground = shown.Process;

        _statusBar.Update();
        long start = Stopwatch.GetTimestamp();
        shown.Update();
        Processes.ChargeForeground(Stopwatch.GetTimestamp() - start);
        _navigationBar.Update();

        // Keys no component of this screen read are dropped: no later frame would want them.
        while (KeyboardInput.TryGetKey(out _))
        {
        }

        // What the app shown changed of the settings, before the clock is written in the way
        // they say: a time zone or a format is in force on the frame that follows the change.
        if (Settings.Revision != _settingsRevision)
        {
            _settingsRevision = Settings.Revision;
            ApplySettings();
            now = SystemClock.Now;
        }

        if (now.Minute != _minute)
        {
            _minute = now.Minute;
            _statusBar.Time = ClockText.Time(now.Hour, now.Minute, Settings.Clock24);
        }

        // A tap on a bar may have opened another screen: this one's turn is over then.
        if (ReferenceEquals(shown, Current))
        {
            start = Stopwatch.GetTimestamp();
            shown.Tick(now);
            Processes.ChargeForeground(Stopwatch.GetTimestamp() - start);
        }

        // What the app's code did to the phone's packages while it ran, once it has returned.
        SyncApps();
        OpenRequest? asked = _packages.TakeOpenRequest();
        AppScreen? opened = asked is null ? null : ScreenOf(asked.Package);
        if (opened is not null)
        {
            Open(opened);
            if (asked?.File is string file)
            {
                opened.OpenFile(file);
            }
        }

        // Not a short-circuit: each call marks its container.
        bool changed = !_drawn;
        changed |= _statusBar.HasChanged();
        changed |= Current.HasChanged();
        changed |= _navigationBar.HasChanged();
        changed |= _mark.Follow();
        return changed;
    }

    /// <summary>
    /// Shows what rings over the screen shown, which comes back once it was answered. Home, or
    /// anything else that takes its place, brings it back.
    /// </summary>
    private void StepRing()
    {
        if (_ring is not null && _ring.IsOver)
        {
            RingingScreen answered = _ring;
            _ring = null;
            Leave(answered);
            answered.Dispose();
        }

        if (_ring is null && Timekeeper.Ringer.Current is Ring ring)
        {
            _ring = new RingingScreen(this, ring)
            {
                Visible = false
            };
        }

        if (_ring is not null)
        {
            Open(_ring);
        }
    }

    /// <summary>
    /// Shows the power menu over the screen shown when the main button was held, but over what
    /// rings, which is to be answered. It goes once it was left, by Home as well, or when
    /// something rings.
    /// </summary>
    private void StepMenu()
    {
        if (_menu is not null && (_menu.IsOver || !ReferenceEquals(_menu, Current)))
        {
            PowerScreen left = _menu;
            _menu = null;
            Close(left);
            left.Dispose();
        }

        if (_button.IsHeld && _menu is null && _ring is null)
        {
            _menu = new PowerScreen(this, Current)
            {
                Visible = false
            };
            Open(_menu);
        }
    }

    /// <summary>Composes the bars and the screen, marks where the finger is and shows the frame.</summary>
    public void Draw()
    {
        // Drawing the screen shown is the work of the app it belongs to; putting the frame on
        // the panel is the shell's.
        long start = Stopwatch.GetTimestamp();
        Gui.Windows.DrawWindows();
        Processes.ChargeForeground(Stopwatch.GetTimestamp() - start);

        Present();
    }

    /// <summary>
    /// Puts the screen on the panel as it is now, when something on it changed. For a function
    /// of the system the phone waits in, called from the app's code while a pass of the loop
    /// is under way: no pointer and no key is read, and nothing of the screen runs. The time
    /// it takes is the app's, whose call is being timed.
    /// </summary>
    public void ShowFrame()
    {
        // Not a short-circuit: each call marks its container.
        bool changed = _statusBar.HasChanged();
        changed |= Current.HasChanged();
        changed |= _navigationBar.HasChanged();
        if (changed)
        {
            Gui.Windows.DrawWindows();
            Present();
        }
    }

    /// <summary>
    /// Gives each package the phone has a screen and a tile, when its packages changed: one
    /// that was installed gets them, and the app of one that was removed, or replaced by
    /// another version, ends.
    /// </summary>
    private void SyncApps()
    {
        if (_packages.Revision == _packagesRevision)
        {
            return;
        }

        _packagesRevision = _packages.Revision;

        List<AppScreen> kept = [];
        foreach (AppPackage package in _packages.GetPackages())
        {
            kept.Add(ScreenOf(package) ?? new AppScreen(this, package) { Visible = false });
        }

        foreach (AppScreen app in _apps)
        {
            if (!kept.Contains(app))
            {
                app.Retire();
            }
        }

        _apps.Clear();
        _apps.AddRange(kept);
        _home.SetApps(_apps);
    }

    /// <summary>
    /// Takes the settings that changed: the skin in their accent, Start as they say, and the
    /// clock written again in their time zone and their way of counting.
    /// </summary>
    private void ApplySettings()
    {
        ShellSkin.UseAccent(Settings.Accent);
        _home.ApplySettings();
        _minute = -1;

        // The skin's sheet may have changed under every component, those of the screens that
        // are not shown too: each is drawn again the next time it shows.
        List<Component> components = Component.Components;
        for (int i = 0; i < components.Count; i++)
        {
            components[i].MarkDirty();
        }

        // Another wallpaper or accent is the shell's memory, not that of the app that chose it.
        Processes.Settle();
    }

    /// <summary>Marks where the finger is on the frame that was composed, and puts the frame on the panel.</summary>
    private void Present()
    {
        _mark.Draw(_canvas);
        _canvas.Display();
        _drawn = true;
    }

    /// <summary>The screen of a package, null when the package has none.</summary>
    private AppScreen? ScreenOf(AppPackage package)
    {
        for (int i = 0; i < _apps.Count; i++)
        {
            if (ReferenceEquals(_apps[i].Package, package))
            {
                return _apps[i];
            }
        }

        return null;
    }

    /// <summary>Hides the screen shown and takes it off the history: the one it was opened from is shown next.</summary>
    private void HideCurrent()
    {
        Current.Visible = false;
        _history.RemoveAt(_history.Count - 1);
    }

    private void Show(Screen screen)
    {
        screen.Visible = true;
        screen.Shown();
        screen.MarkDirty();
        _navigationBar.CanGoBack = _history.Count > 1;

        Log.WriteString("[GlieseOS] screen ");
        Log.WriteString(screen.Name);
        Log.WriteString("\n");
    }

    /// <summary>Escape is Back, for a keyboard on the dock. The other keys go to the components.</summary>
    private bool OnKey(KeyEvent key)
    {
        if (key.Key != Key.Escape)
        {
            return false;
        }

        Back();
        return true;
    }
}
