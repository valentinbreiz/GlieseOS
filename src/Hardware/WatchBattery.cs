using System.Diagnostics;
using GlieseOS.Drivers.Power;

namespace GlieseOS.Hardware;

/// <summary>
/// The watch's battery: read from its power chip (<see cref="Pm5100"/>) every two seconds, and
/// how full it is worked out of that (<see cref="BatteryEstimate"/>). The kernel's loop reads
/// it, and nothing else does, since the chip's bus takes one caller at a time: whoever wants
/// the battery, on any thread, takes <see cref="Status"/>.
/// </summary>
internal static class WatchBattery
{
    private const long PeriodMilliseconds = 2000;

    /// <summary>How many readings in a row may say nothing before the battery is no longer known.</summary>
    private const int MostLost = 5;

    private static bool s_started;
    private static long s_last;
    private static int s_lost;

    /// <summary>The battery at the last reading, null on a machine without one, and while it is not known.</summary>
    public static WatchBatteryStatus? Status { get; private set; }

    /// <summary>The battery the watch has, and how its charge was worked out; null before the first reading.</summary>
    public static BatteryProfile? Profile { get; private set; }
    public static BatteryEstimate? Estimate { get; private set; }

    /// <summary>Reads the battery when it is time to. The kernel's loop calls it at each pass.</summary>
    public static void Step()
    {
        if (Pm5100.Current is not Pm5100 chip)
        {
            return;
        }

        long now = Stopwatch.GetTimestamp() * 1000 / Stopwatch.Frequency;
        if (s_started && now - s_last < PeriodMilliseconds)
        {
            return;
        }

        s_started = true;
        s_last = now;

        // A watch whose own system noted no battery is taken to have the first of the two.
        Profile ??= BatteryProfile.Of(chip.BatteryKilohms) ?? BatteryProfile.First;
        Estimate ??= new BatteryEstimate(Profile);
        BatteryReading reading = chip.Read();
        if (Estimate.Take(reading, now))
        {
            s_lost = 0;
            Status = new WatchBatteryStatus { Percent = Estimate.Shown, Reading = reading };
        }
        else if (++s_lost >= MostLost)
        {
            Status = null;
        }
    }
}
