using System;

namespace GlieseOS.Timekeeping;

/// <summary>
/// The device's times and dates as text, as its clock and its log write them, the day first.
/// </summary>
internal static class ClockText
{
    /// <summary>The years a date typed by hand can be in.</summary>
    public const int FirstYear = 2000;
    public const int LastYear = 2099;

    private const int MinutesInHour = 60;

    private static readonly string[] s_days = ["Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday"];

    private static readonly string[] s_months =
    [
        "January", "February", "March", "April", "May", "June",
        "July", "August", "September", "October", "November", "December"
    ];

    /// <summary>A time of the day as the clock writes it: "09:41", or "9:41 AM".</summary>
    public static string Time(int hour, int minute, bool clock24)
    {
        return clock24 ? Digits(hour, minute, true) : $"{Digits(hour, minute, false)} {Half(hour)}";
    }

    /// <summary>The same without its AM or PM, which <see cref="Half"/> gives.</summary>
    public static string Digits(int hour, int minute, bool clock24)
    {
        if (clock24)
        {
            return $"{TwoDigits(hour)}:{TwoDigits(minute)}";
        }

        int twelve = hour % 12;
        return $"{(twelve == 0 ? 12 : twelve)}:{TwoDigits(minute)}";
    }

    /// <summary>The half of the day an hour is in, as a clock of 12 hours says it.</summary>
    public static string Half(int hour)
    {
        return hour < 12 ? "AM" : "PM";
    }

    /// <summary>
    /// The day in full: "Wednesday 18 November 2026". Written out by hand: the kernel has one
    /// culture, and the names it would give are the same ones.
    /// </summary>
    public static string Date(DateTime now)
    {
        return $"{s_days[(int)now.DayOfWeek]} {now.Day} {s_months[now.Month - 1]} {now.Year}";
    }

    /// <summary>A date as it is typed: "26/12/2026".</summary>
    public static string TypedDate(DateTime date)
    {
        return $"{TwoDigits(date.Day)}/{TwoDigits(date.Month)}/{date.Year}";
    }

    /// <summary>A difference with UTC as people write it: "UTC+01:00", "UTC-03:30", "UTC".</summary>
    public static string Offset(int minutes)
    {
        if (minutes == 0)
        {
            return "UTC";
        }

        int whole = Math.Abs(minutes);
        return $"UTC{(minutes < 0 ? '-' : '+')}{TwoDigits(whole / MinutesInHour)}:{TwoDigits(whole % MinutesInHour)}";
    }

    public static string TwoDigits(int value)
    {
        return value < 10 ? $"0{value}" : value.ToString();
    }
}
