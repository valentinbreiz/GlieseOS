// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;
using Aura.UI.Touch;
using GlieseOS.Apps.Clock;
using GlieseOS.Timekeeping;

namespace GlieseOS.Shell.Phone.Screens;

/// <summary>
/// What rings (<see cref="RingScreen"/>), over the screen that was shown, which comes back once
/// the ring was answered. The screen goes from its background to the accent and back.
/// </summary>
internal sealed class RingingScreen : Screen
{
    private readonly RingScreen _ring;
    private bool _lit;

    /// <summary>Whether it was answered.</summary>
    public bool IsOver => _ring.IsOver;

    public RingingScreen(PhoneShell shell, Ring ring) : base(shell, "Ringing")
    {
        _ring = new RingScreen(ring, ContentWidth);
        Show(_ring.Host.Screen);
    }

    public override void Tick(DateTime now)
    {
        _ring.Pass();
        bool lit = _ring.Host.Screen.IsLit;
        if (lit != _lit)
        {
            _lit = lit;
            SetNormalFrame(lit ? null : Theme.GetFrame("window.screen"));
            MarkDirty();
        }
    }

    protected override void DrawBackground()
    {
        if (_lit)
        {
            GetBuffer().DrawFilledRectangle(Theme.Accent.Color, 0, 0, Width, Height);
        }
    }
}
