namespace GlieseOS.Ui.Blocks;

/// <summary>
/// What a key adds to the text of a field. A time and a date are numbers of a known length:
/// what separates two is put in by itself once the number before it can take no more digits,
/// so "942" types 9:42 and "26122026" 26/12/2026. Its key ends a number that is shorter. A key
/// that can add nothing does nothing.
/// </summary>
internal static class KeyedText
{
    /// <summary>The longest address: four numbers of three digits, and three dots.</summary>
    private const int LongestAddress = 15;

    /// <summary>The largest each number of a time and of a date can be: it has that many digits at most.</summary>
    private static readonly int[] s_time = [23, 59];
    private static readonly int[] s_date = [31, 12, ClockText.LastYear];

    /// <summary>What stands between two numbers.</summary>
    public static char SeparatorOf(FieldKeys keys)
    {
        return keys switch
        {
            FieldKeys.Time => ':',
            FieldKeys.Date => '/',
            _ => '.',
        };
    }

    /// <summary>The text once a digit, or the separator, was typed after it.</summary>
    public static string Add(string text, char key, FieldKeys keys)
    {
        if (keys is not (FieldKeys.Time or FieldKeys.Date))
        {
            return text.Length < LongestAddress ? $"{text}{key}" : text;
        }

        int[] largest = keys == FieldKeys.Time ? s_time : s_date;
        char separator = SeparatorOf(keys);
        int start = text.LastIndexOf(separator) + 1;
        int place = 0;
        for (int i = 0; i < start; i++)
        {
            place += text[i] == separator ? 1 : 0;
        }

        int digits = text.Length - start;
        bool isLast = place >= largest.Length - 1;
        if (key == separator)
        {
            return digits == 0 || isLast ? text : $"{text}{key}";
        }

        int number = 0;
        for (int i = start; i < text.Length; i++)
        {
            number = (number * 10) + (text[i] - '0');
        }

        if (digits < LengthOf(largest[place]) && (number * 10) + (key - '0') <= largest[place])
        {
            return $"{text}{key}";
        }

        return isLast ? text : $"{text}{separator}{key}";
    }

    private static int LengthOf(int number)
    {
        return number < 100 ? 2 : 4;
    }
}
