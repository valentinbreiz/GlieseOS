using System;
using System.Collections.Generic;
using GlieseOS.Apps;
using GlieseOS.Settings;

namespace GlieseOS.Timekeeping;

/// <summary>
/// What the device times: its alarms, its timer, its stopwatch and its world clock. They are the
/// watch's and not an app's, since an app that is left ends: Clock shows them, and they go on
/// without it. They are kept in memory, so they last until the device restarts.
/// </summary>
internal static class Timekeeper
{
    private static readonly List<Alarm> s_ringing = [];

    public static AlarmBook Alarms { get; } = new();

    public static CountdownTimer Timer { get; } = new();

    public static LapTimer Stopwatch { get; } = new();

    public static WorldClock World { get; } = new();

    public static Ringer Ringer { get; } = new();

    /// <summary>The processor's counter, in milliseconds. Setting the clock does not move it.</summary>
    public static long Milliseconds => (long)System.Diagnostics.Stopwatch.GetElapsedTime(0).TotalMilliseconds;

    /// <summary>Has what is due ring. Call it once a pass, whatever the device shows.</summary>
    /// <param name="now">The time the device shows.</param>
    public static void Update(DateTime now)
    {
        long milliseconds = Milliseconds;
        if (Timer.TakeEnd(milliseconds))
        {
            Ringer.Add(Timer.Length);
            AppLog.Write("GlieseOS", $"timer of {DurationText.InWords(Timer.Length / 1000)} rings");
        }

        Ringer.Check(milliseconds);
        Alarms.Check(now, s_ringing);
        for (int i = 0; i < s_ringing.Count; i++)
        {
            Ringer.Add(s_ringing[i]);
            AppLog.Write("GlieseOS", $"alarm of {TimeOf(s_ringing[i])} rings");
        }

        s_ringing.Clear();
    }

    /// <summary>The time of an alarm, as the device writes times.</summary>
    public static string TimeOf(Alarm alarm)
    {
        return ClockText.Time(alarm.Minutes / 60, alarm.Minutes % 60, WatchSettings.Clock24);
    }
}
