// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;

namespace GlieseOS.Sdk;

/// <summary>
/// What rings when its time comes, with the app closed and whatever the device shows: the
/// alarms and the timer, the "alarms" interface. An app has it when its package.xml asks, with
/// &lt;Uses interface="alarms" /&gt;; without it, the app is not loaded.
/// <para>
/// The system shows what rings over everything else, until it is stopped or put off. The
/// alarms and the timer are the device's, so an app sees the ones another app set. The system
/// keeps them until it restarts, and drops them when the last package that asks for the
/// interface is removed.
/// </para>
/// </summary>
public static class Alarms
{
    /// <summary>The most alarms there can be.</summary>
    public const int Most = 20;

    /// <summary>The alarms, in the order of their times.</summary>
    public static AlarmInfo[] All()
    {
        return AlarmsImports.All();
    }

    /// <summary>Adds an alarm that is on and rings once.</summary>
    /// <param name="minutes">Its time, in minutes of the day.</param>
    /// <returns>Its id, 0 when there is no room for one more, or the minutes are no time of the day.</returns>
    public static uint Add(int minutes)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(minutes);
        return AlarmsImports.Add((uint)minutes);
    }

    /// <summary>Gives an alarm another time, and turns it on.</summary>
    /// <returns>False when no alarm has that id, or the minutes are no time of the day.</returns>
    public static bool SetTime(uint id, int minutes)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(minutes);
        return AlarmsImports.SetTime(id, (uint)minutes);
    }

    /// <summary>The days an alarm rings on. With none it rings once, and is off from then on.</summary>
    /// <returns>False when no alarm has that id.</returns>
    public static bool SetDays(uint id, WeekDays days)
    {
        return AlarmsImports.SetDays(id, days);
    }

    /// <summary>Turns an alarm on or off. One that was put off does not ring again for that.</summary>
    /// <returns>False when no alarm has that id.</returns>
    public static bool SetEnabled(uint id, bool enabled)
    {
        return AlarmsImports.SetEnabled(id, enabled);
    }

    /// <returns>False when no alarm has that id.</returns>
    public static bool Remove(uint id)
    {
        return AlarmsImports.Remove(id);
    }

    /// <summary>The timer as it is now.</summary>
    public static TimerInfo Timer => AlarmsImports.Timer();

    /// <summary>Starts the timer, in place of the one that runs.</summary>
    /// <returns>False for a length of nothing, or of more than a day.</returns>
    public static bool StartTimer(int milliseconds)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(milliseconds);
        return AlarmsImports.StartTimer((uint)milliseconds);
    }

    public static void PauseTimer()
    {
        AlarmsImports.PauseTimer();
    }

    public static void ResumeTimer()
    {
        AlarmsImports.ResumeTimer();
    }

    /// <summary>Makes the timer longer, as far as a day.</summary>
    public static void ExtendTimer(int milliseconds)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(milliseconds);
        AlarmsImports.ExtendTimer((uint)milliseconds);
    }

    public static void CancelTimer()
    {
        AlarmsImports.CancelTimer();
    }
}
