// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;

namespace ClockApp;

/// <summary>A city of the world clock: its winter time, and when it has a summer time.</summary>
internal sealed class WorldCity
{
    private const int MinutesInHour = 60;

    private readonly int _winterOffset;
    private readonly SummerTime _summer;

    public string Name { get; }

    /// <param name="winterOffset">The difference of its winter time with UTC, in minutes.</param>
    public WorldCity(string name, int winterOffset, SummerTime summer)
    {
        Name = name;
        _winterOffset = winterOffset;
        _summer = summer;
    }

    /// <summary>The city's difference with UTC at that time, in minutes.</summary>
    public int OffsetAt(DateTime utc)
    {
        return HasSummerTime(utc) ? _winterOffset + MinutesInHour : _winterOffset;
    }

    private bool HasSummerTime(DateTime utc)
    {
        // Each change is written on the clock of the city's winter time, but Europe's, which is one instant for all.
        DateTime winter = utc.AddMinutes(_winterOffset);
        int year = winter.Year;
        return _summer switch
        {
            SummerTime.Europe => utc >= LastSunday(utc.Year, 3).AddHours(1) && utc < LastSunday(utc.Year, 10).AddHours(1),
            SummerTime.NorthAmerica => winter >= Sunday(year, 3, 2).AddHours(2) && winter < Sunday(year, 11, 1).AddHours(1),
            SummerTime.Australia => winter < Sunday(year, 4, 1).AddHours(2) || winter >= Sunday(year, 10, 1).AddHours(2),
            SummerTime.NewZealand => winter < Sunday(year, 4, 1).AddHours(2) || winter >= LastSunday(year, 9).AddHours(2),
            _ => false
        };
    }

    /// <summary>A Sunday of a month, by its place: 1 is the first.</summary>
    private static DateTime Sunday(int year, int month, int place)
    {
        DateTime first = new(year, month, 1);
        return first.AddDays(((7 - (int)first.DayOfWeek) % 7) + ((place - 1) * 7));
    }

    private static DateTime LastSunday(int year, int month)
    {
        DateTime last = new(year, month, DateTime.DaysInMonth(year, month));
        return last.AddDays(-(int)last.DayOfWeek);
    }
}
