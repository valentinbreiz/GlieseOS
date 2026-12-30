// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

namespace Files;

/// <summary>How Files writes a size, a count and a text that has to fit a width.</summary>
internal static class TextFormats
{
    private const ulong Step = 1024;
    private const string Ellipsis = "...";

    private static readonly string[] s_units = ["KB", "MB", "GB", "TB"];

    /// <summary>
    /// A size in bytes, in the largest unit it reaches and to the nearest: "512 B", "1.5 KB",
    /// "12 MB". A size under ten units keeps one decimal.
    /// </summary>
    public static string Size(ulong bytes)
    {
        if (bytes < Step)
        {
            return $"{bytes} B";
        }

        int unit = 0;
        ulong divisor = Step;
        while (bytes / divisor >= Step && unit < s_units.Length - 1)
        {
            divisor *= Step;
            unit++;
        }

        ulong whole = bytes / divisor;
        ulong rest = bytes % divisor;
        if (whole < 10)
        {
            ulong tenths = (whole * 10) + (((rest * 10) + (divisor / 2)) / divisor);
            return tenths < 100 ? $"{tenths / 10}.{tenths % 10} {s_units[unit]}" : $"10 {s_units[unit]}";
        }

        if (rest >= divisor - (divisor / 2))
        {
            whole++;
        }

        // 1023.5 KB and more is a megabyte.
        return whole == Step && unit < s_units.Length - 1 ? $"1.0 {s_units[unit + 1]}" : $"{whole} {s_units[unit]}";
    }

    /// <summary>A count with its noun: "1 item", "3 items".</summary>
    public static string Count(int count, string noun)
    {
        return count == 1 ? $"1 {noun}" : $"{count} {noun}s";
    }

    /// <summary>The end of a text that is too long, after an ellipsis: a path is told apart by its end.</summary>
    public static string Tail(string text, int width)
    {
        if (text.Length <= width)
        {
            return text;
        }

        return width <= Ellipsis.Length ? text.Substring(text.Length - width) : $"{Ellipsis}{text.Substring(text.Length - width + Ellipsis.Length)}";
    }
}
