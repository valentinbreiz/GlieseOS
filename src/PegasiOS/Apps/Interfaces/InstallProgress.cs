// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;
using System.Diagnostics;
using Aura.UI.Touch.Layout;

namespace PegasiOS.Apps.Interfaces;

/// <summary>
/// Shows how far an install is, on the button of the app's layout the app named. The phone
/// waits in the app's call while a package is installed, and its loop draws nothing then: each
/// time the install is further, the button is filled that far and the screen is put on the
/// panel from here.
/// <para>
/// A frame takes the install the time it takes to draw. So one is shown when the progress
/// moved, and <see cref="FramePeriod"/> at least after the one before.
/// </para>
/// </summary>
internal sealed class InstallProgress
{
    /// <summary>The least time between two frames, in milliseconds.</summary>
    private const long FramePeriod = 250;

    private const int Whole = 100;

    private readonly LayoutElement _button;
    private readonly Action _showFrame;

    /// <summary>What the button shows, in hundredths. It only grows.</summary>
    private int _shown = LayoutElement.NoProgress;

    /// <summary>When the last frame was shown, in Stopwatch ticks.</summary>
    private long _lastFrame;

    /// <param name="button">The element that shows the progress.</param>
    /// <param name="showFrame">Puts the screen on the panel as it is now.</param>
    public InstallProgress(LayoutElement button, Action showFrame)
    {
        _button = button;
        _showFrame = showFrame;
    }

    /// <summary>The install is that far, in hundredths.</summary>
    /// <exception cref="LayoutException">The element is not one that shows a progress.</exception>
    public void Report(int hundredths)
    {
        if (hundredths <= _shown)
        {
            return;
        }

        // The first frame and the last are always shown: that it started, and that it is done.
        long now = Stopwatch.GetTimestamp();
        bool due = (now - _lastFrame) * 1000 / Stopwatch.Frequency >= FramePeriod;
        if (_shown != LayoutElement.NoProgress && hundredths < Whole && !due)
        {
            return;
        }

        // An element that shows no progress throws here: nothing is noted as shown, so End
        // has nothing to take back from it.
        _button.SetProgress(hundredths);
        _shown = hundredths;
        _lastFrame = now;
        _showFrame();
    }

    /// <summary>The install is over: the button is a button again.</summary>
    public void End()
    {
        if (_shown != LayoutElement.NoProgress)
        {
            _shown = LayoutElement.NoProgress;
            _button.SetProgress(LayoutElement.NoProgress);
        }
    }
}
