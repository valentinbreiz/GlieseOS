using System;
using System.Drawing;
using Aura.UI.Components;
using Aura.UI.Drawing;
using GlieseOS.Fractals;
using GlieseOS.Hardware;
using GlieseOS.Settings;
using GlieseOS.Timekeeping;

namespace GlieseOS.Shell.Watch;

/// <summary>
/// The watch's face: the time in the middle of the dial, with AM or PM under it on a clock of
/// 12 hours, and how full the battery is near the top. Behind them the dial is black, or
/// shows the wallpaper the settings say (<see cref="WallpaperKind"/>). The face covers the
/// whole panel, and the dial is the largest circle the panel holds.
/// </summary>
internal sealed class WatchFace : Container
{
    /// <summary>How many lines of the watch's text the dial is high: Kernel sizes the font from it.</summary>
    public const int LinesPerDial = 16;

    /// <summary>The time is drawn that many times larger than the text, and AM or PM that many.</summary>
    private const int ClockScale = 4;
    private const int HalfScale = 2;

    private static readonly Color s_background = Color.Black;
    private static readonly Color s_text = Color.White;

    /// <summary>The dial, and what the panel is outside it.</summary>
    private readonly RoundPanel _dial;

    private readonly ScaledLabel _clock;

    /// <summary>AM or PM, under the time. Not shown on a clock of 24 hours.</summary>
    private readonly ScaledLabel _half;

    /// <summary>How full the battery is. Not shown while it is not known. At the top, since the picture has a bright star at the bottom.</summary>
    private readonly BatteryMark _battery;

    /// <summary>The picture behind the time, null until it is first shown, and when it could not be read.</summary>
    private Wallpaper? _picture;
    private bool _pictureRead;

    /// <summary>The fractals behind the time, null while they are not the wallpaper.</summary>
    private FractalShow? _fractals;

    /// <summary>The wallpaper the face shows.</summary>
    private WallpaperKind _wallpaper;

    /// <summary>The minute of the day the clock shows, -1 before the first one, and how it counts the hours.</summary>
    private int _minute = -1;
    private bool _clock24;

    /// <param name="outside">What the panel is outside the dial: transparent only when something behind it covers the screen.</param>
    public WatchFace(int size, Color outside) : base(0, 0, size, size)
    {
        _dial = new RoundPanel(size, outside);
        _clock = new ScaledLabel("00:00", s_text, ClockScale, 0, 0);
        AddChild(_clock);
        _half = new ScaledLabel(ClockText.Half(0), s_text, HalfScale, 0, 0)
        {
            Visible = false
        };
        AddChild(_half);
        _battery = new BatteryMark
        {
            Visible = false
        };
        _battery.X = (size - _battery.Width) / 2;
        _battery.Y = (size / 5) - _battery.Height;
        AddChild(_battery);
        CenterClock();
    }

    /// <summary>Writes the time again when its minute changed, or the way it is written, and goes on with the fractals.</summary>
    public void Tick(DateTime now)
    {
        if (_fractals is not null && _fractals.Step())
        {
            MarkDirty();
        }

        int minute = (now.Hour * 60) + now.Minute;
        bool clock24 = SystemClock.Counts24;
        if (minute == _minute && clock24 == _clock24)
        {
            return;
        }

        _minute = minute;
        _clock24 = clock24;
        _clock.Text = ClockText.Digits(now.Hour, now.Minute, clock24);
        _half.Text = ClockText.Half(now.Hour);
        _half.Visible = !clock24;

        // Another text can have another width.
        CenterClock();
        MarkDirty();
    }

    /// <summary>Shows how full the battery is, or nothing of it when it is not known.</summary>
    public void TakeBattery(BatteryStatus? battery)
    {
        bool known = battery is not null;
        bool changed = (battery is not null && _battery.Show(battery)) || known != _battery.Visible;
        _battery.Visible = known;
        if (changed)
        {
            MarkDirty();
        }
    }

    /// <summary>Takes the wallpaper the settings say.</summary>
    public void TakeWallpaper(WallpaperKind wallpaper)
    {
        _wallpaper = wallpaper;
        FaceFigures.Wallpaper = wallpaper;
        if (_wallpaper == WallpaperKind.Picture && !_pictureRead)
        {
            _pictureRead = true;
            _picture = Wallpaper.Load();
        }

        _fractals = _wallpaper == WallpaperKind.Animated ? _fractals ?? new FractalShow(FractalPlot.Round(Width)) : null;
        MarkDirty();
    }

    /// <summary>The dial's background, under the time.</summary>
    protected override void DrawBackground()
    {
        Clear(s_background);
        if (_wallpaper == WallpaperKind.Picture)
        {
            _picture?.Draw(GetBuffer());
        }
        else if (_fractals is not null)
        {
            GetBuffer().DrawArray(_fractals.Pixels, 0, 0, Width, Width);
        }

        // The picture's corners included.
        _dial.ClearOutside(GetBuffer());
    }

    private void CenterClock()
    {
        _clock.X = (Width - _clock.Width) / 2;
        _clock.Y = (Height - _clock.Height) / 2;
        _half.X = (Width - _half.Width) / 2;
        _half.Y = _clock.Y + _clock.Height;
    }
}
