using System;
using System.Collections.Generic;
using System.Diagnostics;
using Aura.UI;
using Cosmos.Kernel.System.Diagnostics;
using GlieseOS.Apps;
using GlieseOS.Layout;
using GlieseOS.Ui;
using GlieseOS.Ui.Blocks;

namespace GlieseOS;

/// <summary>
/// The watch's shell: its face, the list of its apps, and the app that is open.
/// <list type="bullet">
/// <item>A tap on the face shows the apps.</item>
/// <item>A tap on an app opens it. Its screen is the layout file of the same app of PegasiOS,
/// drawn for the watch (<see cref="WatchLayout"/>).</item>
/// <item>A screen pulled aside from the panel's left edge is Back: it goes from a page of an
/// app to the one above, from an app to the list, and from the list to the face. An app that
/// is left ends: it starts afresh the next time it is opened.</item>
/// <item>An app whose code throws, or whose layout the watch does not draw, ends too: the
/// watch goes back to the list.</item>
/// </list>
/// The watch's panel is square. On a screen that is not, a virtual machine's, the shell shows
/// the panel in its middle, at the size the kernel gives it.
/// </summary>
internal sealed class WatchShell
{
    /// <summary>The screen of the list of the apps, in the layout files' own words.</summary>
    private const string AppsLayout = "<Screen><ListBox id=\"apps\" fill=\"true\" onTap=\"open\" /></Screen>";

    /// <summary>The apps, in the order of their rows: each has its layout under Resources/Apps/.</summary>
    private static readonly string[] s_apps = ["About", "Settings", "Files"];

    private readonly WatchFace _face;
    private readonly WatchView _view;

    /// <summary>The panel's width and height, and where its top left corner is on the screen.</summary>
    private readonly int _panel;
    private readonly int _left;
    private readonly int _top;

    /// <summary>The list of the apps while it is shown, or under the app that is open.</summary>
    private AppHost? _launcher;

    /// <summary>The app that is open, null for none.</summary>
    private AppHost? _app;

    /// <summary>The row of the app a tap asked for, opened once the list's own code has returned. -1 for none.</summary>
    private int _opening = -1;

    /// <summary>The watch's place on its network, as the app was last told of it.</summary>
    private WatchNetworkStatus? _network;

    /// <summary>The minute of the day last seen, and how the clock counted the hours then.</summary>
    private int _minute = -1;
    private bool _clock24;
    private bool _wasDown;
    private bool _pressedFace;

    /// <summary>The time, as the watch writes it ("09:41", "9:41 AM").</summary>
    public string Time { get; private set; } = "00:00";

    /// <summary>Whether the last <see cref="Update"/> saw the minute change, or the way the time is written.</summary>
    public bool MinuteChanged { get; private set; }

    /// <param name="screenWidth">The width of the screen the kit composes on.</param>
    /// <param name="panel">The width and the height of the watch's panel.</param>
    public WatchShell(int screenWidth, int screenHeight, int panel)
    {
        _panel = panel;
        _left = (screenWidth - panel) / 2;
        _top = (screenHeight - panel) / 2;

        // Under the face and the apps, so that the pointer's mark leaves no trace around the panel.
        if (panel < screenWidth || panel < screenHeight)
        {
            _ = new Backdrop(screenWidth, screenHeight, _left + (panel / 2), _top + (panel / 2), panel / 2);
        }

        WatchSkin.Load();
        WatchText.Use(Gui.Font);

        _face = new WatchFace(panel, panel)
        {
            X = _left,
            Y = _top
        };
        _view = new WatchView(_left, _top, panel)
        {
            Visible = false
        };
    }

    /// <summary>Reads the time and the finger, and moves what is shown. Call it once a pass.</summary>
    /// <returns>True when a frame has to be drawn.</returns>
    public bool Update(DateTime now)
    {
        int minute = (now.Hour * 60) + now.Minute;
        MinuteChanged = minute != _minute || WatchSettings.Clock24 != _clock24;
        if (MinuteChanged)
        {
            _minute = minute;
            _clock24 = WatchSettings.Clock24;
            Time = ClockText.Time(now.Hour, now.Minute, _clock24);
            _launcher?.SetTime(Time);
            _app?.SetTime(Time);
        }

        PointerManager pointer = Gui.Pointer;
        bool down = pointer.IsLeftButtonDown;
        if (_face.Visible)
        {
            _face.Tick(now);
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
                _app = null;
                _opening = -1;
                ShowApps();
            }
        }

        _wasDown = down;
        return _face.Visible ? _face.RefreshDirty() : _view.IsDirty();
    }

    /// <summary>A pass while the list of the apps or an app is shown: the app's own code runs from here.</summary>
    private void StepApps(DateTime now)
    {
        if (MinuteChanged)
        {
            _app?.MinuteChanged?.Invoke();
        }

        WatchNetworkStatus network = WatchNetwork.Status;
        if (!ReferenceEquals(network, _network))
        {
            _network = network;
            _app?.NetworkChanged?.Invoke();
        }

        _view.Step(Stopwatch.GetTimestamp() * 1000 / Stopwatch.Frequency);

        AppHost? shown = _view.Host;
        if (_opening >= 0)
        {
            int index = _opening;
            _opening = -1;
            Open(index);
        }
        else if (shown is not null && shown.Leaving)
        {
            if (ReferenceEquals(shown, _app))
            {
                _app = null;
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
        AppHost launcher = new("Apps", _panel);
        WatchLayout.Build("Apps", AppsLayout, launcher);

        List<string> names = [];
        for (int i = 0; i < s_apps.Length; i++)
        {
            names.Add(s_apps[i]);
        }

        WatchElement list = launcher.Find("apps");
        if (list is ListBlock rows)
        {
            rows.SetApps(names);
        }

        launcher.On("open", () =>
        {
            _opening = list.SelectedIndex;
            list.SelectedIndex = -1;
        });
        launcher.SetTime(Time);

        _launcher = launcher;
        _face.Visible = false;
        _view.Visible = true;
        _view.Show(launcher);
        WriteScreen("Apps");
    }

    /// <summary>Opens an app: its layout is read, and its code fills it.</summary>
    private void Open(int index)
    {
        if (index < 0 || index >= s_apps.Length)
        {
            return;
        }

        string name = s_apps[index];
        AppHost app = new(name, _panel);
        WatchLayout.Build($"{name}.xml", WatchResources.ReadText($"Apps/{name}/{name}.xml"), app);

        CodeOf(name).Start(app);
        app.SetTime(Time);

        _app = app;
        _view.Show(app);
        WriteScreen(name);
    }

    /// <summary>The code of an app, which fills its layout: what a module of the app's package would be.</summary>
    private static IWatchApp CodeOf(string name)
    {
        return name switch
        {
            "About" => new AboutSample(),
            "Settings" => new SettingsSample(),
            "Files" => new FilesSample(),
            _ => throw new InvalidOperationException($"The watch has no code for {name}.")
        };
    }

    private void ShowFace(DateTime now)
    {
        _launcher = null;
        _view.Visible = false;
        _face.Visible = true;
        _face.Tick(now);
        _face.TakeWallpaper();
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
