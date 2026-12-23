using System;
using System.Drawing;
using Aura.UI.Touch;

namespace GlieseOS;

/// <summary>
/// The watch's face: a ring in the accent color at the edge of the dial, and the time in its
/// middle. It covers the whole panel, and the dial is the largest circle the panel holds.
/// </summary>
internal sealed class WatchFace : Container
{
    /// <summary>How many lines of the watch's text the dial is high: Kernel sizes the font from it.</summary>
    public const int LinesPerDial = 16;

    /// <summary>The time is drawn that many times larger than the text.</summary>
    private const int ClockScale = 4;

    /// <summary>The pixels left between the ring and the edge of the panel.</summary>
    private const int EdgeMargin = 2;

    /// <summary>The ring is one part in that many of the dial thick.</summary>
    private const int RingPerDial = 80;

    private const int MinRingThickness = 3;

    private static readonly Color s_background = Color.Black;
    private static readonly Color s_accent = Color.FromArgb(0xFF, 0x3E, 0x65, 0xFF);
    private static readonly Color s_text = Color.White;

    private readonly ScaledLabel _clock;

    /// <summary>The minute of the day the clock shows, -1 before the first one.</summary>
    private int _minute = -1;

    /// <summary>The time shown, as text ("09:41").</summary>
    public string Time => _clock.Text;

    public WatchFace(int width, int height) : base(0, 0, width, height)
    {
        _clock = new ScaledLabel("00:00", s_text, ClockScale, 0, 0);
        AddChild(_clock);
        CenterClock();
    }

    /// <summary>Writes the time again when its minute changed.</summary>
    /// <returns>True when the time shown changed.</returns>
    public bool Tick(DateTime now)
    {
        int minute = (now.Hour * 60) + now.Minute;
        if (minute == _minute)
        {
            return false;
        }

        _minute = minute;
        _clock.Text = $"{TwoDigits(now.Hour)}:{TwoDigits(now.Minute)}";

        // Another text can have another width.
        CenterClock();
        return true;
    }

    /// <summary>The panel's background and the ring, under the time.</summary>
    protected override void DrawBackground()
    {
        Clear(s_background);

        int diameter = Math.Min(Width, Height);
        int thickness = Math.Max(MinRingThickness, diameter / RingPerDial);
        Shapes.DrawRing(GetBuffer(), Width / 2, Height / 2, (diameter / 2) - EdgeMargin, thickness, s_accent);
    }

    private void CenterClock()
    {
        _clock.X = (Width - _clock.Width) / 2;
        _clock.Y = (Height - _clock.Height) / 2;
    }

    private static string TwoDigits(int value)
    {
        return value < 10 ? "0" + value : value.ToString();
    }
}
