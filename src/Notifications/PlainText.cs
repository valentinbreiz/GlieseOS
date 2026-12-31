using System.Text;

namespace GlieseOS.Notifications;

/// <summary>Makes a text of a phone one the device can draw: what its font has no shape for goes, and it is no longer than it may be.</summary>
internal static class PlainText
{
    private const char Ellipsis = '\u2026';

    /// <summary>What stands for a picture (an emoji), which the font does not have. Several in a row are one.</summary>
    private const char Picture = '\uFFFD';

    /// <param name="most">The most characters it may have: the end of a longer one is left out, and says so.</param>
    /// <param name="keepsLines">Whether its line breaks stay. They are spaces otherwise.</param>
    public static string Of(string? text, int most, bool keepsLines = false)
    {
        StringBuilder plain = new();
        char last = '\n';
        foreach (char given in text ?? string.Empty)
        {
            char next = Shown(given);
            if (next == '\0' || (next == Picture && last == Picture))
            {
                continue;
            }

            if (next == '\n' && !keepsLines)
            {
                next = ' ';
            }

            // One space or one line break between two words, whatever there was.
            if (next is ' ' or '\n' && last is ' ' or '\n')
            {
                if (next == '\n' && last == ' ')
                {
                    plain[^1] = '\n';
                    last = '\n';
                }

                continue;
            }

            plain.Append(next);
            last = next;
        }

        int length = plain.Length;
        while (length > 0 && plain[length - 1] is ' ' or '\n')
        {
            length--;
        }

        return length <= most ? plain.ToString(0, length) : plain.ToString(0, most - 1).TrimEnd() + Ellipsis;
    }

    /// <summary>What a character is shown as, a zero for nothing.</summary>
    private static char Shown(char given)
    {
        return given switch
        {
            '\n' or '\u2028' or '\u2029' => '\n',
            '\t' => ' ',
            < ' ' or (>= '\u007F' and < '\u00A0') => '\0',
            // A hyphen that shows at the end of a line alone, and what says which way to write, or how to draw what is before.
            '\u00AD' or (>= '\u200B' and <= '\u200F') or (>= '\u202A' and <= '\u202E') or (>= '\u2060' and <= '\u206F') or (>= '\uFE00' and <= '\uFE0F') or '\uFEFF' => '\0',
            // Half of a character past the first 65536, which are the pictures.
            >= '\uD800' and <= '\uDFFF' => Picture,
            _ => char.IsWhiteSpace(given) ? ' ' : given
        };
    }
}
