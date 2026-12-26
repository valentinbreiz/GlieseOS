namespace GlieseOS.Runtime.Apps;

/// <summary>
/// The ends of the lines of a text a file holds. A text area has a line feed at the end of a
/// line, and a file written on Windows has a carriage return before it: the text area takes the
/// file's text with line feeds alone, and gives it back as the file had it.
/// </summary>
internal static class LineEnds
{
    private const string Windows = "\r\n";
    private const string LineFeed = "\n";

    /// <summary>Whether a carriage return and a line feed end a line of the text.</summary>
    public static bool HasWindowsLines(string text)
    {
        return text.Contains(Windows);
    }

    /// <summary>The text with a line feed where a carriage return and a line feed end a line.</summary>
    public static string ToLineFeeds(string text)
    {
        return text.Replace(Windows, LineFeed);
    }

    /// <summary>
    /// The text with a carriage return before each line feed: what <see cref="ToLineFeeds"/> took,
    /// a line feed that had none before it in the file gets one.
    /// </summary>
    public static string ToWindowsLines(string text)
    {
        return text.Replace(LineFeed, Windows);
    }
}
