// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

namespace PegasiOS.Apps;

/// <summary>An action of an app the kernel runs on a period, while the app is on the screen.</summary>
internal sealed class AppTimer
{
    /// <summary>The number the app gave the action.</summary>
    public int Action { get; }

    /// <summary>The period, in milliseconds.</summary>
    public int Interval { get; }

    /// <summary>When the next call is due, on the clock the app is ticked with. Negative until the first tick sets it.</summary>
    public long Due { get; set; } = -1;

    public AppTimer(int action, int interval)
    {
        Action = action;
        Interval = interval;
    }
}
