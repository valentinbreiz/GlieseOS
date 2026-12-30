// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

namespace Store;

/// <summary>How the Store writes a size, and a text that has to fit a width.</summary>
internal static class TextFormats
{
    private const uint Step = 1024;
    private const string Ellipsis = "...";

    /// <summary>
    /// A size in bytes, in the largest unit it reaches and to the nearest: "512 B", "1.5 KB",
    /// "12 MB". A size under ten units keeps one decimal.
    /// </summary>
    public static string Size(uint bytes)
    {
        if (bytes < Step)
        {
            return $"{bytes} B";
        }

        bool megabytes = bytes / Step >= Step;
        uint divisor = megabytes ? Step * Step : Step;
        string unit = megabytes ? "MB" : "KB";

        uint whole = bytes / divisor;
        uint rest = bytes % divisor;
        if (whole < 10)
        {
            uint tenths = (whole * 10) + ((uint)(((ulong)rest * 10) + (divisor / 2)) / divisor);
            return tenths < 100 ? $"{tenths / 10}.{tenths % 10} {unit}" : $"10 {unit}";
        }

        if (rest >= divisor - (divisor / 2))
        {
            whole++;
        }

        // 1023.5 KB and more is a megabyte.
        return whole == Step && !megabytes ? "1.0 MB" : $"{whole} {unit}";
    }

    /// <summary>The start of a text that is too long, before an ellipsis.</summary>
    public static string Head(string text, int width)
    {
        if (text.Length <= width)
        {
            return text;
        }

        return width <= Ellipsis.Length ? text.Substring(0, width) : $"{text.Substring(0, width - Ellipsis.Length)}{Ellipsis}";
    }
}
