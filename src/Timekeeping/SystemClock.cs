using System;
using Cosmos.Kernel.System.Diagnostics;
using GlieseOS.Network;
using GlieseOS.Settings;

namespace GlieseOS.Timekeeping;

/// <summary>
/// The device's clock: the machine's, which Cosmos reads once when the kernel starts and counts
/// on from, moved by what the user set by hand, then by the time zone. The machine's is taken
/// for UTC, and on a watch it is no time at all: its firmware gives the 31st of December
/// 2018 plus what the processor's counter counted, which goes on across a restart. So the
/// device asks its network for the time (<see cref="NetworkTime"/>), and moves the kernel's
/// clock to it, until its user says not to or sets the time by hand. All of it is kept in
/// memory and nothing is written to the machine: the device asks again once it restarts.
/// </summary>
internal static class SystemClock
{
    /// <summary>Taken to change the clock: a screen sets it, and so does the network's thread.</summary>
    private static readonly object s_change = new();

    /// <summary>What is added to the machine's clock for the time to be UTC, in ticks.</summary>
    private static long s_correction;

    /// <summary>Whether the device asks its network for the time. It does until the time or the date is set by hand.</summary>
    public static bool IsAutomatic { get; private set; } = true;

    /// <summary>Whether the time shown was set by hand.</summary>
    public static bool IsSetByHand { get; private set; }

    /// <summary>Whether the kernel's clock is the network's since the device started.</summary>
    public static bool IsFromNetwork { get; private set; }

    /// <summary>The time server that gave it, empty before one did.</summary>
    public static string Server { get; private set; } = string.Empty;

    /// <summary>The settings, whose time zone the time is shown in. Null before the kernel read them.</summary>
    private static SystemSettings? s_settings;

    /// <summary>The time zone, as its difference with UTC in minutes.</summary>
    public static int TimeOffset => s_settings?.TimeOffset ?? 0;

    /// <summary>Whether the clock counts 24 hours. It counts 12, with AM and PM, otherwise.</summary>
    public static bool Counts24 => s_settings?.Clock24 ?? true;

    /// <summary>The time in UTC.</summary>
    public static DateTime Utc => DateTime.UtcNow.AddTicks(s_correction);

    /// <summary>The time in the device's time zone: the one the device shows.</summary>
    public static DateTime Now => Utc.AddMinutes(TimeOffset);

    /// <summary>Takes the settings, whose time zone is in force on every clock from then on.</summary>
    public static void Use(SystemSettings settings)
    {
        s_settings = settings;
    }

    /// <summary>Sets the time, the date staying as it is. The minute starts now.</summary>
    /// <param name="minutes">The time in the device's time zone, in minutes of the day.</param>
    public static void SetTime(int minutes)
    {
        Set(Now.Date.AddMinutes(minutes));
    }

    /// <summary>Sets the date, the time staying as it is.</summary>
    public static void SetDate(DateTime date)
    {
        Set(date.Date.Add(Now.TimeOfDay));
    }

    /// <summary>
    /// Has the device ask its network for the time, or not any more. A time set by hand is
    /// shown until a server gives another. Turned off, the clock goes on from where it is.
    /// </summary>
    public static void SetAutomatic(bool automatic)
    {
        lock (s_change)
        {
            IsAutomatic = automatic;
            if (automatic && IsFromNetwork)
            {
                // The kernel's clock is a server's already.
                s_correction = 0;
                IsSetByHand = false;
            }
        }

        if (automatic)
        {
            NetworkLink.WantTime();
        }

        WriteToLog();
    }

    /// <summary>Moves the kernel's clock to the time a server gave.</summary>
    public static void TakeNetworkTime(DateTime utc, string server)
    {
        lock (s_change)
        {
            long moved = MachineClock.Set(utc);
            IsFromNetwork = true;
            Server = server;
            if (IsAutomatic)
            {
                s_correction = 0;
                IsSetByHand = false;
            }
            else
            {
                // Turned off while the server was asked: what the device shows stays.
                s_correction -= moved;
            }
        }

        WriteToLog();
    }

    /// <summary>Writes the time to the kernel's log, once what the device shows of it changed.</summary>
    public static void WriteToLog()
    {
        DateTime now = Now;
        Log.WriteString($"[GlieseOS] clock {ClockText.TypedDate(now)} {ClockText.Time(now.Hour, now.Minute, Counts24)}, {ClockText.Offset(TimeOffset)}\n");
    }

    private static void Set(DateTime local)
    {
        DateTime utc = local.AddMinutes(-TimeOffset);
        lock (s_change)
        {
            IsAutomatic = false;
            IsSetByHand = true;

            // The Store checks a certificate's dates against the kernel's clock. Unless a server
            // gave that clock its time, what is set by hand is closer to it.
            if (!IsFromNetwork)
            {
                MachineClock.Set(utc);
            }

            s_correction = utc.Ticks - DateTime.UtcNow.Ticks;
        }

        WriteToLog();
    }
}
