namespace GlieseOS.Timekeeping;

/// <summary>Lengths of time as text: what a timer and a stopwatch show, what is typed for a timer, and a length in words.</summary>
internal static class DurationText
{
    private const int SecondsInMinute = 60;
    private const int SecondsInHour = 60 * SecondsInMinute;
    private const int MillisecondsInSecond = 1000;
    private const int MaxTypedSeconds = 24 * SecondsInHour;

    /// <summary>What is left of a timer: "5:00", "1:30:00". A second that has started is whole.</summary>
    public static string Left(long milliseconds)
    {
        return Digits((milliseconds + MillisecondsInSecond - 1) / MillisecondsInSecond);
    }

    /// <summary>What a stopwatch counted: "0:12.34", and past an hour "1:02:03".</summary>
    public static string Elapsed(long milliseconds)
    {
        long seconds = milliseconds / MillisecondsInSecond;
        return seconds >= SecondsInHour ? Digits(seconds) : $"{Digits(seconds)}.{ClockText.TwoDigits((int)(milliseconds % MillisecondsInSecond / 10))}";
    }

    /// <summary>A length in words, its two largest parts: "1 h 30 min", "5 min", "2 days 3 h".</summary>
    public static string InWords(long seconds)
    {
        long minutes = seconds / SecondsInMinute;
        long hours = seconds / SecondsInHour;
        long days = hours / 24;
        if (days > 0)
        {
            return Two(days, days == 1 ? "day" : "days", hours % 24, "h");
        }

        return hours > 0 ? Two(hours, "h", minutes % 60, "min") : Two(minutes, "min", seconds % SecondsInMinute, "s");
    }

    /// <summary>Reads a length typed as minutes and seconds, or hours, minutes and seconds: "5:00", "1:30:00".</summary>
    /// <returns>False when the text is no length, or one of nothing or of more than a day.</returns>
    public static bool TryRead(string text, out int seconds)
    {
        seconds = 0;
        string[] parts = text.Split(':');
        if (parts.Length is not (2 or 3))
        {
            return false;
        }

        for (int i = 0; i < parts.Length; i++)
        {
            string part = parts[i];
            if (part.Length is not (1 or 2) || !char.IsAsciiDigit(part[0]) || !char.IsAsciiDigit(part[^1]))
            {
                return false;
            }

            seconds = (seconds * 60) + int.Parse(part);
        }

        return seconds is > 0 and <= MaxTypedSeconds;
    }

    private static string Digits(long seconds)
    {
        int rest = (int)(seconds % SecondsInHour);
        string end = ClockText.TwoDigits(rest % SecondsInMinute);
        long hours = seconds / SecondsInHour;
        return hours > 0 ? $"{hours}:{ClockText.TwoDigits(rest / SecondsInMinute)}:{end}" : $"{rest / SecondsInMinute}:{end}";
    }

    private static string Two(long first, string firstUnit, long second, string secondUnit)
    {
        if (first == 0)
        {
            return $"{second} {secondUnit}";
        }

        return second == 0 ? $"{first} {firstUnit}" : $"{first} {firstUnit} {second} {secondUnit}";
    }
}
