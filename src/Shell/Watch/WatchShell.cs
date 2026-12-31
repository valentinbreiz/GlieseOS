using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using Aura.UI;
using Aura.UI.Input;
using Aura.UI.Screens;
using Aura.UI.Touch;
using Cosmos.Kernel.System.Diagnostics;
using Cosmos.Kernel.System.Graphics;
using GlieseOS.Apps;
using GlieseOS.Drivers.Bluetooth.Link;
using GlieseOS.Hardware;
using GlieseOS.Notifications;
using GlieseOS.Packages;
using GlieseOS.Processes;
using GlieseOS.Settings;
using GlieseOS.Storage;
using GlieseOS.Timekeeping;

namespace GlieseOS.Shell.Watch;

/// <summary>
/// The watch's shell: its face, the list of its apps, and the app that is open.
/// <list type="bullet">
/// <item>A tap on the face shows the apps.</item>
/// <item>A tap on an app opens it. Its screen is a layout file of GlieseOS, drawn for the
/// watch (<see cref="WatchView"/>). The apps are packages (<see cref="AppSystem"/>), the ones
/// the phone has.</item>
/// <item>A screen pulled aside from the panel's left edge is Back: it goes from a page of an
/// app to the one above, from an app to the list, and from the list to the face. An app that
/// is left ends: it starts afresh the next time it is opened.</item>
/// <item>An app that stops, or that cannot be opened, leaves a screen that says why.</item>
/// <item>An alarm, or the timer, rings over whatever is shown, which comes back as it was once
/// the ring was answered (<see cref="RingScreen"/>).</item>
/// <item>The crown held asks over whatever is shown whether to restart or to shut down
/// (<see cref="PowerMenu"/>), but over what rings, which is to be answered.</item>
/// <item>A phone that asks to be paired has its code shown over whatever is shown but what rings
/// (<see cref="PairingScreen"/>).</item>
/// <item>A notification of the phone makes the watch vibrate, whatever is shown, and shows over the
/// face: at once, or once the face is back (<see cref="NotificationScreen"/>).</item>
/// </list>
/// The watch's panel is square. On a screen that is not, a virtual machine's, the shell shows
/// the panel in its middle, at the size the kernel gives it.
/// </summary>
internal sealed partial class WatchShell : IShell
{
    /// <summary>The screen of the list of the apps, in the layout files' own words.</summary>
    private const string AppsLayout = "<Screen title=\"\"><ListBox id=\"apps\" fill=\"true\" onTap=\"open\" /></Screen>";

    /// <summary>The screen that says why an app is not there.</summary>
    private const string NoticeLayout = "<Screen title=\"\"><Label id=\"notice\" wrap=\"true\" /></Screen>";

    /// <summary>The accents the apps take in turn in their list, when they are not in the watch's: those of the phone's tiles.</summary>
    private static readonly Accent[] s_tiles = [Accent.Palette[0], Accent.Palette[2], Accent.Palette[5]];

    private readonly Canvas _canvas;
    private readonly AppSystem _system;

    /// <summary>The packages of the list, in the order of their rows.</summary>
    private readonly List<AppPackage> _packages = [];

    private readonly WatchFace _face;
    private readonly WatchView _view;

    /// <summary>What the panel shows while the face is not: the list, an app, what rings, the power menu, a phone's code or its notification.</summary>
    private AppHost? _shown;

    /// <summary>The panel's width and height, and where its top left corner is on the screen.</summary>
    private readonly int _panel;
    private readonly int _left;
    private readonly int _top;

    /// <summary>The list of the apps while it is shown, or under the app that is open.</summary>
    private AppHost? _launcher;

    /// <summary>The app that is open, null for none, and its process: a screen that only says why an app is not there has none.</summary>
    private AppHost? _app;
    private RunningProcess? _process;

    /// <summary>What rings over the rest, null for nothing.</summary>
    private RingScreen? _ring;

    /// <summary>The power menu over the rest, null while it is not asked for. What rings takes its place.</summary>
    private PowerMenu? _menu;

    /// <summary>The code of a phone that is being paired, null while there is none. What rings takes its place too.</summary>
    private PairingScreen? _pairing;

    /// <summary>The notification over the face, null while there is none. Anything else that comes over takes its place.</summary>
    private NotificationScreen? _notification;

    /// <summary>The last code the wearer of the watch told no to: it is not shown again while the phone hears of it.</summary>
    private string? _declined;

    /// <summary>Whether it is the face that comes back after any of them.</summary>
    private bool _overFace;

    /// <summary>The row of the app a tap asked for, opened once the list's own code has returned. -1 for none.</summary>
    private int _opening = -1;

    /// <summary>The settings, what <see cref="SystemSettings.Revision"/> was when the watch last took them, and the accent its skin is in.</summary>
    private readonly SystemSettings _settings;
    private int _settingsRevision = -1;
    private int _accent;

    /// <summary>The minute of the day last seen, and how the clock counted the hours then.</summary>
    private int _minute = -1;
    private bool _clock24;
    private bool _wasDown;
    private bool _pressedFace;

    /// <summary>The time, as the watch writes it ("09:41", "9:41 AM").</summary>
    private string Time { get; set; } = "00:00";

    /// <summary>Whether the last <see cref="Update"/> saw the minute change, or the way the time is written.</summary>
    private bool MinuteChanged { get; set; }

    /// <summary>Whether an app is open: its module leaves garbage as it runs.</summary>
    private bool RunsModule => _app?.Module is not null;

    /// <param name="canvas">The screen the kit composes on.</param>
    /// <param name="panel">The width and the height of the watch's panel.</param>
    /// <param name="storage">Where the apps' files and the packages the Store installs are kept.</param>
    /// <param name="settings">The settings, which the apps of the packages read too.</param>
    private WatchShell(Canvas canvas, int panel, IFileStore storage, SystemSettings settings)
    {
        int screenWidth = canvas.Width;
        int screenHeight = canvas.Height;
        _canvas = canvas;
        _settings = settings;
        _panel = panel;
        _left = (screenWidth - panel) / 2;
        _top = (screenHeight - panel) / 2;

        WatchSkin.Load();

        // Each frame has to cover the whole screen, or the pointer's mark leaves a trace. Around a
        // panel smaller than the screen a backdrop does, and shows through outside the circle. The
        // watch's panel is the screen: nothing is behind it, and what is outside is black.
        bool framed = panel < screenWidth || panel < screenHeight;
        Color outside = framed ? Color.Transparent : Theme.Colors.Background;
        if (framed)
        {
            _ = new Backdrop(screenWidth, screenHeight, _left + (panel / 2), _top + (panel / 2), panel / 2);
        }

        _face = new WatchFace(panel, outside)
        {
            X = _left,
            Y = _top
        };
        _view = new WatchView(_left, _top, panel, outside)
        {
            Visible = false,
            Stepped = Vibrator.Tick
        };
        _system = new AppSystem(canvas, storage, settings, ShowFrame);
        TakeSettings();
    }

    /// <summary>A pass of what the panel shows, once the finger was read.</summary>
    /// <returns>True when a frame has to be drawn.</returns>
    private bool Step(DateTime now)
    {
        int minute = (now.Hour * 60) + now.Minute;
        MinuteChanged = minute != _minute || SystemClock.Counts24 != _clock24;
        if (MinuteChanged)
        {
            _minute = minute;
            _clock24 = SystemClock.Counts24;
            Time = ClockText.Time(now.Hour, now.Minute, _clock24);
            _launcher?.Screen.Time = Time;
            _app?.Screen.Time = Time;
            _ring?.Host.Screen.Time = Time;
            _notification?.Host.Screen.Time = Time;
        }

        if (PhoneNotifications.Book.TakeArrival() && _ring is null)
        {
            Vibrator.Notice();
        }

        if (_ring is null && Timekeeper.Ringer.Current is Ring ring)
        {
            CoverShown();
            _menu = null;
            _pairing = null;
            _notification = null;
            ShowRing(ring);
        }
        else if (_ring is null && PhoneLink.Current?.Code is string code && code != _pairing?.Code && code != _declined)
        {
            CoverShown();
            _menu = null;
            _notification = null;
            _pairing = new PairingScreen(code, _panel);
            Show(_pairing.Host);
            WriteScreen(_pairing.Host.Name);
        }
        else if (_ring is null && _pairing is null && _menu is null && _pointer is { IsButtonHeld: true })
        {
            CoverShown();
            _notification = null;
            _menu = new PowerMenu(_panel);
            Show(_menu.Host);
            WriteScreen(_menu.Host.Name);
        }
        else if ((_notification is null ? _face.Visible : !_notification.IsRead) && PhoneNotifications.Book.TakeUnseen(out int others) is PhoneNotification last)
        {
            CoverShown();
            _notification = new NotificationScreen(PhoneNotifications.Book, last, others, _panel);
            Show(_notification.Host);
            WriteScreen(_notification.Host.Name);
        }

        PointerManager pointer = Gui.Pointer;
        bool down = pointer.IsLeftButtonDown;
        if (_ring is not null)
        {
            StepRing(_ring, now);
        }
        else if (_menu is not null)
        {
            StepMenu(_menu, now);
        }
        else if (_pairing is not null)
        {
            StepPairing(_pairing, now);
        }
        else if (_notification is not null)
        {
            StepNotification(_notification, now);
        }
        else if (_face.Visible)
        {
            _face.Tick(now);
            _face.TakeBattery(Battery.Status);
            if (down && !_wasDown)
            {
                _pressedFace = IsOnPanel(pointer.X, pointer.Y);
            }
            else if (!down && _wasDown && _pressedFace)
            {
                _pressedFace = false;
                ShowApps();
            }
        }
        else
        {
            try
            {
                StepApps(now);
            }
            catch (Exception ex)
            {
                // An app whose code threw, or whose layout the watch does not draw, is ended:
                // the watch goes on, on the list of its apps.
                Log.WriteString("[GlieseOS] app failed: ");
                Log.WriteString(ex.Message);
                Log.WriteString("\n");
                EndApp();
                _opening = -1;
                ShowApps();
            }
        }

        if (_settings.Revision != _settingsRevision)
        {
            TakeSettings();
        }

        _wasDown = down;
        return _face.Visible ? _face.HasChanged() : _view.HasChanged();
    }

    /// <summary>Takes the settings that changed: the skin in their accent, and the face's wallpaper. The clocks read theirs.</summary>
    private void TakeSettings()
    {
        _settingsRevision = _settings.Revision;
        if (_settings.AccentIndex != _accent)
        {
            try
            {
                Theme.UseAccent(_settings.Accent);
                _accent = _settings.AccentIndex;
            }
            catch (Exception ex)
            {
                // The skin could not be painted: the watch keeps the accent it had.
                Log.WriteString($"[GlieseOS] accent failed: {ex.Message}\n");
            }
        }

        _face.TakeWallpaper(_settings.Wallpaper);
        _view.MarkDirty();
    }

    /// <summary>Something comes over the face, the list or the app: none of them sees the finger meanwhile.</summary>
    private void CoverShown()
    {
        if (_menu is null && _pairing is null && _notification is null)
        {
            _overFace = _face.Visible;
        }

        _pressedFace = false;
        _face.Visible = false;
        _view.Visible = true;
    }

    /// <summary>Shows what rings, over what was covered.</summary>
    private void ShowRing(Ring ring)
    {
        _ring = new RingScreen(ring, _panel);
        Show(_ring.Host);
        WriteScreen("Ringing");
    }

    /// <summary>A pass while something rings. Once it was answered, what waits behind it rings, or what it was over comes back.</summary>
    private void StepRing(RingScreen ring, DateTime now)
    {
        ring.Pass();
        _view.Update();
        if (!ring.IsOver)
        {
            return;
        }

        _ring = null;
        if (Timekeeper.Ringer.Current is Ring next)
        {
            ShowRing(next);
        }
        else
        {
            Uncover(now);
        }
    }

    /// <summary>A pass while the power menu is shown. A watch that did what it was asked does not come back from it.</summary>
    private void StepMenu(PowerMenu menu, DateTime now)
    {
        _view.Update();
        if (menu.IsOver)
        {
            _menu = null;
            Uncover(now);
        }
    }

    /// <summary>A pass while a phone's code is shown. It goes once the phone has it, or was told no.</summary>
    private void StepPairing(PairingScreen pairing, DateTime now)
    {
        _view.Update();
        if (pairing.IsOver)
        {
            _declined = pairing.Code;
        }

        if (pairing.IsOver || PhoneLink.Current?.Code != pairing.Code)
        {
            _pairing = null;
            Uncover(now);
        }
    }

    /// <summary>A pass while a notification is over the face.</summary>
    private void StepNotification(NotificationScreen notification, DateTime now)
    {
        _view.Update();
        notification.Pass(Gui.Pointer.IsLeftButtonDown || Gui.Pointer.Wheel != 0);
        if (notification.IsOver)
        {
            _notification = null;
            Uncover(now);
        }
    }

    /// <summary>Shows again what was covered, as it was.</summary>
    private void Uncover(DateTime now)
    {
        if (_overFace)
        {
            ShowFace(now);
        }
        else if ((_app ?? _launcher) is AppHost under)
        {
            Show(under);
            WriteScreen(under.Name);
            under.Module?.ShownAgain(under.Screen.ShowEvent);
        }
    }

    /// <summary>A pass while the list of the apps or an app is shown: the app's own code runs from here.</summary>
    private void StepApps(DateTime now)
    {
        long start = Stopwatch.GetTimestamp();
        long milliseconds = start * 1000 / Stopwatch.Frequency;
        _view.Update();
        _app?.Module?.Tick(milliseconds);
        Processes.ChargeForeground(Stopwatch.GetTimestamp() - start);

        // What the app's code did or asked for, once it has returned.
        AppHost? shown = _shown;
        OpenRequest? asked = _system.Packages.TakeOpenRequest();
        if (_app?.Module?.Fault is string fault)
        {
            string name = _app.Name;
            EndApp();
            ShowNotice(name, $"Stopped: {fault}");
        }
        else if (asked is not null)
        {
            Open(asked.Package, asked.File);
        }
        else if (_opening >= 0)
        {
            int index = _opening;
            _opening = -1;
            Open(_packages[index], null);
        }
        else if (shown is not null && shown.Screen.LeaveRequested)
        {
            if (ReferenceEquals(shown, _app))
            {
                EndApp();
                ShowApps();
            }
            else
            {
                ShowFace(now);
            }
        }
    }

    /// <summary>Shows the list of the apps, made anew: an app that was open is ended.</summary>
    private void ShowApps()
    {
        AppHost launcher = new("Apps", _panel, "Apps", AppsLayout);
        List<ListRow> rows = [];
        _packages.Clear();
        _packages.AddRange(_system.Packages.GetPackages());
        for (int i = 0; i < _packages.Count; i++)
        {
            rows.Add(RowOf(_packages[i].DisplayName, rows.Count));
        }

        ScreenElement list = launcher.Find("apps");
        list.SetRows(rows);
        launcher.On("open", () =>
        {
            _opening = list.SelectedIndex;
            list.SelectedIndex = -1;
        });
        _launcher = launcher;
        _face.Visible = false;
        _view.Visible = true;
        Show(launcher);
        WriteScreen("Apps");
    }

    /// <summary>Opens the app of a package, in place of the one that is open.</summary>
    /// <param name="file">The path of the file it opens, null for none.</param>
    private void Open(AppPackage package, string? file)
    {
        EndApp();
        if (!package.IsValidated)
        {
            // Its code is checked first, which takes a while: a frame says so.
            ShowNotice(package.DisplayName, "Opening...");
            ShowFrame();
        }

        AppHost? app = null;
        RunningProcess process = Processes.Start(package.DisplayName, () => app?.Leave(), static () => { });
        Processes.Foreground = process;
        _process = process;
        try
        {
            app = new AppHost(package.Name, _panel, package.Layout, package.ReadLayout());
            _system.Load(package, app, file);
        }
        catch (Exception ex)
        {
            EndApp();
            ShowNotice(package.DisplayName, $"Not opened: {ex.Message}");
            return;
        }

        _app = app;
        Show(app);
        WriteScreen(package.Name);
    }

    /// <summary>Ends the app that is open: its code is not called again.</summary>
    private void EndApp()
    {
        _app = null;
        if (_process is not null)
        {
            Processes.Remove(_process);
            _process = null;
        }
    }

    /// <summary>Shows a screen with a text in place of an app. Back leaves it as it leaves an app.</summary>
    private void ShowNotice(string title, string text)
    {
        AppHost notice = new(title, _panel, "Notice", NoticeLayout);
        notice.Screen.Title = title;
        notice.Find("notice").Text = text;
        notice.Log(text);

        _app = notice;
        Show(notice);
    }

    /// <summary>Has the panel show a screen, with the time at its top.</summary>
    private void Show(AppHost host)
    {
        host.Screen.Time = Time;
        _shown = host;
        _view.Show(host.Screen);
    }

    /// <summary>The row of an app in the list: its name, and the color its letter is on.</summary>
    private ListRow RowOf(string name, int index)
    {
        return new ListRow(RowIcon.None, name, string.Empty, string.Empty)
        {
            Tile = (_settings.AccentTiles ? Theme.Accent : s_tiles[index % s_tiles.Length]).Color
        };
    }

    /// <summary>
    /// Puts the app's screen on the panel as it is now. For a function of the system the watch
    /// waits in, called from the app's code: no finger is read, and nothing of the app runs.
    /// </summary>
    private void ShowFrame()
    {
        _view.Refresh();
        if (_view.HasChanged())
        {
            Gui.Windows.DrawWindows();
            _canvas.Display();
        }
    }

    private void ShowFace(DateTime now)
    {
        _launcher = null;
        _view.Visible = false;
        _face.Visible = true;
        _face.Tick(now);
        _face.TakeBattery(Battery.Status);
        _face.TakeWallpaper(_settings.Wallpaper);
        WriteScreen("Face");
    }

    private bool IsOnPanel(int x, int y)
    {
        int radius = _panel / 2;
        int dx = x - _left - radius;
        int dy = y - _top - radius;
        return (dx * dx) + (dy * dy) <= radius * radius;
    }

    private static void WriteScreen(string name)
    {
        Log.WriteString("[GlieseOS] screen ");
        Log.WriteString(name);
        Log.WriteString("\n");
    }
}
