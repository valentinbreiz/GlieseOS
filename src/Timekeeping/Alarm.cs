using System;
using System.Collections.Generic;

namespace GlieseOS.Timekeeping;

/// <summary>An alarm: a time of the day, the days it rings on, and whether it is on.</summary>
internal sealed class Alarm
{
    public const int MinutesInDay = 24 * 60;

    private const int DaysInWeek = 7;

    /// <summary>The names of the days, in the order of <see cref="AlarmDays"/>.</summary>
    private static readonly string[] s_names = ["Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun"];

    /// <summary>What an app names it by, from 1. No other alarm had it since the device started.</summary>
    public int Id { get; init; }

    /// <summary>The time it rings at, in minutes of the day. <see cref="AlarmBook.SetTime"/> changes it.</summary>
    public int Minutes { get; set; }

    public AlarmDays Days { get; set; }

    public bool On { get; set; } = true;

    /// <summary>The minute it last rang in: a clock that is moved back a little does not ring it twice.</summary>
    public DateTime Rang { get; set; }

    public Alarm(int minutes)
    {
        Minutes = minutes;
    }

    /// <summary>Whether it rings in that minute.</summary>
    public bool RingsAt(DateTime minute)
    {
        return On && (minute.Hour * 60) + minute.Minute == Minutes && minute != Rang && RingsOn(minute.DayOfWeek);
    }

    /// <summary>When it rings next, after the minute of that time. Null for an alarm that is off.</summary>
    public DateTime? Next(DateTime now)
    {
        if (!On)
        {
            return null;
        }

        // The same day of the next week is the last that can be: its time is over for today.
        for (int i = 0; i <= DaysInWeek; i++)
        {
            DateTime at = now.Date.AddDays(i).AddMinutes(Minutes);
            if (at > now && RingsOn(at.DayOfWeek))
            {
                return at;
            }
        }

        return null;
    }

    /// <summary>The days as text: "Once", "Every day", "Weekdays", "Weekends", "Mon, Wed, Fri".</summary>
    public string DaysText()
    {
        switch (Days)
        {
            case AlarmDays.None:
                return "Once";
            case AlarmDays.EveryDay:
                return "Every day";
            case AlarmDays.Weekdays:
                return "Weekdays";
            case AlarmDays.Weekend:
                return "Weekends";
        }

        List<string> names = [];
        for (int i = 0; i < DaysInWeek; i++)
        {
            if ((Days & DayAt(i)) != 0)
            {
                names.Add(s_names[i]);
            }
        }

        return string.Join(", ", names);
    }

    /// <summary>A day by its place in the week, Monday being 0.</summary>
    public static AlarmDays DayAt(int index)
    {
        return (AlarmDays)(1 << index);
    }

    private bool RingsOn(DayOfWeek day)
    {
        // .NET's week starts on Sunday.
        return Days == AlarmDays.None || (Days & DayAt(((int)day + DaysInWeek - 1) % DaysInWeek)) != 0;
    }
}
