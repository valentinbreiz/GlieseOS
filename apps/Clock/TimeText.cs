// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;
using GlieseOS.Sdk;

namespace ClockApp;

/// <summary>Times of the day as text. A time is in minutes of the day.</summary>
internal static class TimeText
{
    public const int MinutesInDay = 24 * MinutesInHour;

    private const int MinutesInHour = 60;
    private const int Noon = 12;

    /// <summary>A time as the device's clock writes it: "09:41", or "9:41 AM".</summary>
    public static string Write(int minutes)
    {
        return Write(minutes, Phone.Clock24);
    }

    public static string Write(int minutes, bool clock24)
    {
        int hour = minutes / MinutesInHour;
        string rest = TwoDigits(minutes % MinutesInHour);
        if (clock24)
        {
            return $"{TwoDigits(hour)}:{rest}";
        }

        return $"{(hour % Noon == 0 ? Noon : hour % Noon)}:{rest} {(hour < Noon ? "AM" : "PM")}";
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

    /// <summary>Reads a time typed in 24 hours: "18:42", "9:05".</summary>
    /// <returns>False when the text is no time.</returns>
    public static bool TryRead(string text, out int minutes)
    {
        minutes = 0;
        string[] parts = text.Split(':');
        if (parts.Length != 2
            || !TryReadNumber(parts[0], out int hour) || hour >= MinutesInDay / MinutesInHour
            || parts[1].Length != 2 || !TryReadNumber(parts[1], out int minute) || minute >= MinutesInHour)
        {
            return false;
        }

        minutes = (hour * MinutesInHour) + minute;
        return true;
    }

    /// <summary>Reads a number of one or two digits, and nothing else.</summary>
    public static bool TryReadNumber(string text, out int number)
    {
        number = 0;
        if (text.Length is not (1 or 2))
        {
            return false;
        }

        foreach (char c in text)
        {
            if (!char.IsAsciiDigit(c))
            {
                return false;
            }

            number = (number * 10) + (c - '0');
        }

        return true;
    }

    public static string TwoDigits(int value)
    {
        return value < 10 ? $"0{value}" : value.ToString();
    }
}
