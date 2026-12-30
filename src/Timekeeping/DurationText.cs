namespace GlieseOS.Timekeeping;

/// <summary>A length of time as text, for what rings and for the log.</summary>
internal static class DurationText
{
    private const int SecondsInMinute = 60;
    private const int SecondsInHour = 60 * SecondsInMinute;

    /// <summary>A length in words, its two largest parts: "1 h 30 min", "5 min", "45 s". The longest is a timer's, a day.</summary>
    public static string InWords(long seconds)
    {
        long minutes = seconds / SecondsInMinute;
        long hours = seconds / SecondsInHour;
        return hours > 0 ? Two(hours, "h", minutes % 60, "min") : Two(minutes, "min", seconds % SecondsInMinute, "s");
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
