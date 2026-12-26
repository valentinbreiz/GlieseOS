using System;
using System.Drawing;
using Aura.UI.Touch;
using Cosmos.Kernel.System.Graphics;
using GlieseOS.Ui;

namespace GlieseOS;

/// <summary>
/// The watch's face: the time in the middle of the dial, with AM or PM under it on a clock of
/// 12 hours, and how full the battery is near the top. Behind them the dial is black, or
/// shows a picture when the settings say so. The face covers the whole panel, and the dial is
/// the largest circle the panel holds.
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

    /// <summary>What the panel is outside the dial.</summary>
    private readonly Color _outside;

    private readonly ScaledLabel _clock;

    /// <summary>AM or PM, under the time. Not shown on a clock of 24 hours.</summary>
    private readonly ScaledLabel _half;

    /// <summary>How full the battery is. Not shown while it is not known. At the top, since the picture has a bright star at the bottom.</summary>
    private readonly BatteryMark _battery;

    /// <summary>The picture behind the time, null until it is first shown, and when it could not be read.</summary>
    private Wallpaper? _wallpaper;
    private bool _wallpaperRead;
    private bool _wallpaperShown;

    /// <summary>The minute of the day the clock shows, -1 before the first one, and how it counts the hours.</summary>
    private int _minute = -1;
    private bool _clock24;

    private bool _batteryShown;

    /// <param name="outside">What the panel is outside the dial: transparent only when something behind it covers the screen.</param>
    public WatchFace(int width, int height, Color outside) : base(0, 0, width, height)
    {
        _outside = outside;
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
        _battery.X = (width - _battery.Width) / 2;
        _battery.Y = (height / 5) - _battery.Height;
        AddChild(_battery);
        CenterClock();
    }

    /// <summary>Writes the time again when its minute changed, or the way it is written.</summary>
    public void Tick(DateTime now)
    {
        int minute = (now.Hour * 60) + now.Minute;
        bool clock24 = WatchSettings.Clock24;

        // Told each time: the kit shows every child again with the face.
        _half.Visible = !clock24;
        if (minute == _minute && clock24 == _clock24)
        {
            return;
        }

        _minute = minute;
        _clock24 = clock24;
        _clock.Text = ClockText.Digits(now.Hour, now.Minute, clock24);
        _half.Text = ClockText.Half(now.Hour);

        // Another text can have another width.
        CenterClock();
        MarkDirty();
    }

    /// <summary>Shows how full the battery is, or nothing of it when it is not known.</summary>
    public void TakeBattery(WatchBatteryStatus? battery)
    {
        // Told each time, as AM and PM are.
        bool known = battery is not null;
        bool changed = (battery is not null && _battery.Show(battery)) || known != _batteryShown;
        _battery.Visible = known;
        _batteryShown = known;
        if (changed)
        {
            MarkDirty();
        }
    }

    /// <summary>Shows the picture behind the time, or takes it away, as the settings say. Call it when the face comes back.</summary>
    public void TakeWallpaper()
    {
        if (WatchSettings.Wallpaper && !_wallpaperRead)
        {
            _wallpaperRead = true;
            _wallpaper = Wallpaper.Load();
        }

        _wallpaperShown = WatchSettings.Wallpaper;
        MarkDirty();
    }

    /// <summary>The dial's background, under the time.</summary>
    protected override void DrawBackground()
    {
        Clear(s_background);
        if (_wallpaperShown)
        {
            _wallpaper?.Draw(GetBuffer());
        }

        ClearAroundDial(Math.Min(Width, Height) / 2);
    }

    private void CenterClock()
    {
        _clock.X = (Width - _clock.Width) / 2;
        _clock.Y = (Height - _clock.Height) / 2;
        _half.X = (Width - _half.Width) / 2;
        _half.Y = _clock.Y + _clock.Height;
    }

    /// <summary>Clears the panel outside the dial, the picture's corners included.</summary>
    private void ClearAroundDial(int radius)
    {
        Canvas canvas = GetBuffer();
        int middle = Width / 2;
        for (int row = 0; row < Height; row++)
        {
            float dy = row + 0.5f - (Height / 2f);
            float squared = (radius * radius) - (dy * dy);
            int half = squared <= 0f ? 0 : (int)MathF.Sqrt(squared);
            canvas.DrawFilledRectangle(_outside, 0, row, middle - half, 1);
            canvas.DrawFilledRectangle(_outside, middle + half, row, Width - middle - half, 1);
        }
    }
}
