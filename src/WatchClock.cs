using System;
using Cosmos.Kernel.System.Diagnostics;

namespace GlieseOS;

/// <summary>
/// The watch's clock: the machine's, which Cosmos reads once when the kernel starts and counts
/// on from, moved by what the user set by hand, then by the time zone. The machine's is taken
/// for UTC, and on the watch it is no time at all: its firmware gives the 31st of December
/// 2018 plus what the processor's counter counted, which goes on across a restart. So the
/// watch asks its network for the time (<see cref="NetworkTime"/>), and moves the kernel's
/// clock to it. What is set by hand stays over that. All of it is kept in memory and nothing
/// is written to the machine: the watch asks again once it restarts.
/// </summary>
internal static class WatchClock
{
    /// <summary>What is added to the machine's clock for the time to be UTC, in ticks.</summary>
    private static long s_correction;

    /// <summary>Whether the time or the date was set by hand since the watch started.</summary>
    public static bool IsSetByHand { get; private set; }

    /// <summary>Whether the kernel's clock is the network's since the watch started.</summary>
    public static bool IsFromNetwork { get; private set; }

    /// <summary>The time in UTC.</summary>
    public static DateTime Utc => DateTime.UtcNow.AddTicks(s_correction);

    /// <summary>The time in the watch's time zone: the one the watch shows.</summary>
    public static DateTime Now => Utc.AddMinutes(WatchSettings.TimeOffset);

    /// <summary>Sets the time, the date staying as it is. The minute starts now.</summary>
    /// <param name="minutes">The time in the watch's time zone, in minutes of the day.</param>
    public static void SetTime(int minutes)
    {
        Set(Now.Date.AddMinutes(minutes));
    }

    /// <summary>Sets the date, the time staying as it is.</summary>
    public static void SetDate(DateTime date)
    {
        Set(date.Date.Add(Now.TimeOfDay));
    }

    /// <summary>Moves the kernel's clock to the time a server gave. A time set by hand is still the one shown.</summary>
    public static void TakeNetworkTime(DateTime utc)
    {
        long moved = MachineClock.Set(utc);
        if (IsSetByHand)
        {
            s_correction -= moved;
        }

        IsFromNetwork = true;
        WriteToLog();
    }

    /// <summary>Writes the time to the kernel's log, once what the watch shows of it changed.</summary>
    public static void WriteToLog()
    {
        DateTime now = Now;
        Log.WriteString($"[GlieseOS] clock {ClockText.TypedDate(now)} {ClockText.Time(now.Hour, now.Minute, WatchSettings.Clock24)}, {ClockText.Offset(WatchSettings.TimeOffset)}\n");
    }

    private static void Set(DateTime local)
    {
        s_correction = local.AddMinutes(-WatchSettings.TimeOffset).Ticks - DateTime.UtcNow.Ticks;
        IsSetByHand = true;
        WriteToLog();
    }
}
