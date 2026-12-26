using System;
using System.Drawing;
using Aura.UI.Touch;
using GlieseOS.Ui;

namespace GlieseOS;

/// <summary>
/// The watch's face: a ring in the watch's accent at the edge of the dial, and the time in its
/// middle, with AM or PM under it on a clock of 12 hours. It covers the whole panel, and the
/// dial is the largest circle the panel holds.
/// </summary>
internal sealed class WatchFace : Container
{
    /// <summary>How many lines of the watch's text the dial is high: Kernel sizes the font from it.</summary>
    public const int LinesPerDial = 16;

    /// <summary>The time is drawn that many times larger than the text, and AM or PM that many.</summary>
    private const int ClockScale = 4;
    private const int HalfScale = 2;

    /// <summary>The pixels left between the ring and the edge of the panel.</summary>
    private const int EdgeMargin = 2;

    /// <summary>The ring is one part in that many of the dial thick.</summary>
    private const int RingPerDial = 80;

    private const int MinRingThickness = 3;

    private static readonly Color s_background = Color.Black;
    private static readonly Color s_text = Color.White;

    private readonly ScaledLabel _clock;

    /// <summary>AM or PM, under the time. Not shown on a clock of 24 hours.</summary>
    private readonly ScaledLabel _half;

    /// <summary>The minute of the day the clock shows, -1 before the first one, and how it counts the hours.</summary>
    private int _minute = -1;
    private bool _clock24;

    public WatchFace(int width, int height) : base(0, 0, width, height)
    {
        _clock = new ScaledLabel("00:00", s_text, ClockScale, 0, 0);
        AddChild(_clock);
        _half = new ScaledLabel(ClockText.Half(0), s_text, HalfScale, 0, 0)
        {
            Visible = false
        };
        AddChild(_half);
        CenterClock();
    }

    /// <summary>Writes the time again when its minute changed, or the way it is written.</summary>
    public void Tick(DateTime now)
    {
        int minute = (now.Hour * 60) + now.Minute;
        bool clock24 = WatchSettings.Clock24;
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

    /// <summary>The panel's background and the ring, under the time.</summary>
    protected override void DrawBackground()
    {
        Clear(s_background);

        int diameter = Math.Min(Width, Height);
        int thickness = Math.Max(MinRingThickness, diameter / RingPerDial);
        Shapes.DrawRing(GetBuffer(), Width / 2, Height / 2, (diameter / 2) - EdgeMargin, thickness, WatchColors.Accent);
    }

    private void CenterClock()
    {
        _clock.X = (Width - _clock.Width) / 2;
        _clock.Y = (Height - _clock.Height) / 2;
        _half.X = (Width - _half.Width) / 2;
        _half.Y = _clock.Y + _clock.Height;
    }
}
