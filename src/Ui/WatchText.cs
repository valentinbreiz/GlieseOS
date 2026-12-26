using System.Collections.Generic;
using System.Drawing;
using Aura.UI;
using Cosmos.Kernel.System.Graphics;
using Cosmos.Kernel.System.Graphics.Fonts;

namespace GlieseOS.Ui;

/// <summary>
/// The text of the watch's screens, in three sizes of the watch's font: the body, which is the
/// size PegasiOS writes in (glyphs of 38 pixels in lines of 32), a smaller one for what says
/// less, and a large one for a time that is looked at (a timer, a stopwatch). Text is measured,
/// cut to a width and put on several lines here.
/// </summary>
internal static class WatchText
{
    public static readonly TextStyle Body = new(38, 32, 26);
    public static readonly TextStyle Small = new(30, 26, 21);
    public static readonly TextStyle Large = new(112, 84, 70);

    /// <summary>The font's outlines, null when the kernel fell back to a bitmap font.</summary>
    private static TrueTypeFont? s_font;

    /// <summary>What ends a text that was cut.</summary>
    private static string s_ellipsis = "...";

    /// <summary>Takes the font the kit was started with. Call it once, before any text is measured.</summary>
    public static void Use(Font font)
    {
        if (font is not OutlineFont outline)
        {
            return;
        }

        TrueTypeFont trueType = outline.TrueType;
        s_font = trueType;
        Body.Ascent = trueType.GetAscent(Body.SizePx);
        Small.Ascent = trueType.GetAscent(Small.SizePx);
        Large.Ascent = trueType.GetAscent(Large.SizePx);
        if (trueType.HasGlyph('\u2026'))
        {
            s_ellipsis = "\u2026";
        }
    }

    public static int Measure(string text, TextStyle style)
    {
        if (text.Length == 0)
        {
            return 0;
        }

        TrueTypeFont? font = s_font;
        return font is null ? Gui.Font.MeasureString(text) : font.MeasureString(text, style.SizePx);
    }

    /// <summary>Draws a text, the top of its line at y.</summary>
    public static void Draw(Canvas canvas, string text, TextStyle style, Color color, int x, int y)
    {
        if (text.Length == 0)
        {
            return;
        }

        TrueTypeFont? font = s_font;
        if (font is null)
        {
            canvas.DrawString(text, Gui.Font, color, x, y);
            return;
        }

        canvas.DrawString(text, font, style.SizePx, color, x, y + style.Baseline - style.Ascent);
    }

    /// <summary>The text, or its start and an ellipsis when it is wider than that.</summary>
    public static string Fit(string text, TextStyle style, int width)
    {
        if (width <= 0)
        {
            return string.Empty;
        }

        if (Measure(text, style) <= width)
        {
            return text;
        }

        int room = width - Measure(s_ellipsis, style);
        int length = LongestStart(text, style, room);
        while (length > 0 && text[length - 1] == ' ')
        {
            length--;
        }

        return length <= 0 ? string.Empty : $"{text.Substring(0, length)}{s_ellipsis}";
    }

    /// <summary>
    /// The text on lines no wider than that: cut between two words, inside a word wider than a
    /// line, and where the text has a new line. What is past the last line allowed ends it
    /// with an ellipsis.
    /// </summary>
    public static List<string> Wrap(string text, TextStyle style, int width, int maxLines)
    {
        List<string> lines = [];
        if (text.Length == 0 || width <= 0 || maxLines <= 0)
        {
            return lines;
        }

        bool cut = false;
        string[] paragraphs = text.Split('\n');
        for (int p = 0; p < paragraphs.Length && !cut; p++)
        {
            string[] words = paragraphs[p].Split(' ');
            string line = string.Empty;
            for (int w = 0; w < words.Length && !cut; w++)
            {
                string word = words[w];
                if (word.Length == 0)
                {
                    continue;
                }

                string candidate = line.Length == 0 ? word : $"{line} {word}";
                if (Measure(candidate, style) <= width)
                {
                    line = candidate;
                    continue;
                }

                if (line.Length > 0)
                {
                    cut = !Add(lines, line, maxLines);
                    line = string.Empty;
                }

                // A word wider than a line goes on as many as it takes.
                string rest = word;
                for (int guard = 0; guard < word.Length && !cut && Measure(rest, style) > width; guard++)
                {
                    int start = System.Math.Max(1, LongestStart(rest, style, width));
                    cut = !Add(lines, rest.Substring(0, start), maxLines);
                    rest = rest.Substring(start);
                }

                line = rest;
            }

            if (!cut && line.Length > 0)
            {
                cut = !Add(lines, line, maxLines);
            }
        }

        if (cut && lines.Count > 0)
        {
            int last = lines.Count - 1;
            lines[last] = Fit($"{lines[last]}{s_ellipsis}", style, width);
        }

        return lines;
    }

    /// <summary>Adds a line while there is room for one.</summary>
    /// <returns>False when the lines are full: the text is cut there.</returns>
    private static bool Add(List<string> lines, string line, int maxLines)
    {
        if (lines.Count >= maxLines)
        {
            return false;
        }

        lines.Add(line);
        return true;
    }

    /// <summary>How many characters from the start of the text fit in that width.</summary>
    private static int LongestStart(string text, TextStyle style, int width)
    {
        TrueTypeFont? font = s_font;
        int used = 0;
        char previous = '\0';
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (font is null)
            {
                used += Gui.Font.Width;
            }
            else
            {
                if (previous != '\0')
                {
                    used += font.GetKerning(previous, c, style.SizePx);
                }

                used += font.GetAdvance(c, style.SizePx);
            }

            if (used > width)
            {
                return i;
            }

            previous = c;
        }

        return text.Length;
    }
}
