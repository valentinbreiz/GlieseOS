namespace GlieseOS.Ui.Blocks;

/// <summary>
/// What a key adds to the text of a field. A time and a date are numbers of a known length:
/// what separates two is put in by itself once the number before it can take no more digits,
/// so "942" types 9:42 and "26122026" 26/12/2026. Its key ends a number that is shorter. A key
/// that can add nothing does nothing.
/// <para>
/// A length of time is typed from its end, as on a kitchen timer: "500" is 5:00 and "13000"
/// 1:30:00. It has no separator to type, and the key of one types two zeros.
/// </para>
/// </summary>
internal static class KeyedText
{
    /// <summary>The longest address: four numbers of three digits, and three dots.</summary>
    private const int LongestAddress = 15;

    /// <summary>What the key that types two zeros stands for.</summary>
    public const char TwoZeros = 'z';

    /// <summary>The digits of the longest length of time: hours, minutes and seconds.</summary>
    private const int LongestDuration = 6;

    /// <summary>The largest each number of a time and of a date can be: it has that many digits at most.</summary>
    private static readonly int[] s_time = [23, 59];
    private static readonly int[] s_date = [31, 12, ClockText.LastYear];

    /// <summary>What the key beside the 0 types: what stands between two numbers, or two zeros.</summary>
    public static char SeparatorOf(FieldKeys keys)
    {
        return keys switch
        {
            FieldKeys.Time => ':',
            FieldKeys.Date => '/',
            FieldKeys.Duration => TwoZeros,
            _ => '.',
        };
    }

    /// <summary>The text once a digit, or the separator, was typed after it.</summary>
    public static string Add(string text, char key, FieldKeys keys)
    {
        if (keys == FieldKeys.Duration)
        {
            return Duration($"{Digits(text)}{(key == TwoZeros ? "00" : key.ToString())}", text);
        }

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

    /// <summary>The text once its last character was taken away: the last digit of a length of time.</summary>
    public static string Erase(string text, FieldKeys keys)
    {
        if (text.Length == 0)
        {
            return text;
        }

        if (keys != FieldKeys.Duration)
        {
            return text.Substring(0, text.Length - 1);
        }

        string digits = Digits(text);
        return digits.Length <= 1 ? string.Empty : Duration(digits.Substring(0, digits.Length - 1), text);
    }

    /// <summary>The digits typed of a length of time, without the zeros before them.</summary>
    private static string Digits(string text)
    {
        return text.Replace(":", string.Empty).TrimStart('0');
    }

    /// <summary>Writes the digits typed as a length of time, two by two from the last.</summary>
    /// <param name="before">What there is when they are too many.</param>
    private static string Duration(string digits, string before)
    {
        string typed = digits.TrimStart('0');
        if (typed.Length == 0 || typed.Length > LongestDuration)
        {
            return before;
        }

        string all = typed.PadLeft(3, '0');
        int seconds = all.Length - 2;
        int minutes = seconds - 2;
        return minutes > 0
            ? $"{all.Substring(0, minutes)}:{all.Substring(minutes, 2)}:{all.Substring(seconds)}"
            : $"{all.Substring(0, seconds)}:{all.Substring(seconds)}";
    }

    private static int LengthOf(int number)
    {
        return number < 100 ? 2 : 4;
    }
}
