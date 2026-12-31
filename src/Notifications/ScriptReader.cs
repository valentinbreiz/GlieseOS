using System;
using System.Collections.Generic;
using System.Text;

namespace GlieseOS.Notifications;

/// <summary>
/// Reads an object written in JavaScript, as an app of the phone writes one for a Bangle.js: JSON,
/// but for a character that is a byte or an escape of JavaScript (<c>\xE9</c>, <c>\v</c>,
/// <c>\7</c>), and a text that can be in base 64 (<c>atob("4uk=")</c>). Nothing is run. What the
/// text holds was written by anybody who can write to the phone: whatever it is, reading it ends
/// and throws nothing.
/// </summary>
internal ref struct ScriptReader
{
    /// <summary>The most objects and lists one in another.</summary>
    private const int Deepest = 8;

    private readonly ReadOnlySpan<byte> _text;
    private int _at;

    private ScriptReader(ReadOnlySpan<byte> text)
    {
        _text = text;
    }

    /// <summary>Reads the object a text starts with.</summary>
    /// <param name="values">Takes its texts, its numbers as they are written, true and false. A value that is null, an object or a list is left out.</param>
    /// <param name="length">How long the object is.</param>
    /// <returns>False when the text starts with no whole object.</returns>
    public static bool TryRead(ReadOnlySpan<byte> text, Dictionary<string, string> values, out int length)
    {
        ScriptReader reader = new(text);
        bool isWhole = reader.TryObject(values, 0);
        length = reader._at;
        return isWhole;
    }

    private bool TryObject(Dictionary<string, string>? values, int depth)
    {
        if (depth == Deepest || !Take('{'))
        {
            return false;
        }

        if (Take('}'))
        {
            return true;
        }

        do
        {
            if (!TryName(out string name) || !Take(':') || !TryValue(out string? value, depth + 1))
            {
                return false;
            }

            if (value is not null)
            {
                values?[name] = value;
            }
        }
        while (Take(','));

        return Take('}');
    }

    private bool TryList(int depth)
    {
        if (depth == Deepest || !Take('['))
        {
            return false;
        }

        if (Take(']'))
        {
            return true;
        }

        do
        {
            if (!TryValue(out _, depth + 1))
            {
                return false;
            }
        }
        while (Take(','));

        return Take(']');
    }

    private bool TryName(out string name)
    {
        return Next() is '"' or '\'' ? TryString(out name) : TryWord(out name);
    }

    /// <param name="value">Null for what has no text of its own.</param>
    private bool TryValue(out string? value, int depth)
    {
        value = null;
        switch (Next())
        {
            case '{':
                return TryObject(null, depth);
            case '[':
                return TryList(depth);
            case '"' or '\'':
                bool isWhole = TryString(out string text);
                value = text;
                return isWhole;
            default:
                if (!TryWord(out string word))
                {
                    return false;
                }

                if (word == "atob")
                {
                    return TryBase64(out value);
                }

                value = word is "null" or "undefined" ? null : word;
                return true;
        }
    }

    private bool TryBase64(out string? value)
    {
        value = null;
        if (!Take('(') || Next() is not ('"' or '\'') || !TryString(out string written) || !Take(')'))
        {
            return false;
        }

        byte[] bytes = new byte[(written.Length / 4 * 3) + 3];
        if (!Convert.TryFromBase64String(written, bytes, out int length))
        {
            return false;
        }

        value = Encoding.Latin1.GetString(bytes, 0, length);
        return true;
    }

    /// <summary>A number, true, false, null, or a name with no quotes.</summary>
    private bool TryWord(out string word)
    {
        SkipSpaces();
        int start = _at;
        while (_at < _text.Length && (char.IsAsciiLetterOrDigit((char)_text[_at]) || _text[_at] is (byte)'_' or (byte)'$' or (byte)'.' or (byte)'+' or (byte)'-'))
        {
            _at++;
        }

        word = Encoding.Latin1.GetString(_text[start.._at]);
        return word.Length != 0;
    }

    private bool TryString(out string value)
    {
        StringBuilder text = new();
        byte quote = _text[_at++];
        while (_at < _text.Length)
        {
            byte next = _text[_at++];
            if (next == quote)
            {
                value = text.ToString();
                return true;
            }

            if (next != '\\')
            {
                text.Append((char)next);
            }
            else if (!TryEscape(text))
            {
                break;
            }
        }

        value = string.Empty;
        return false;
    }

    private bool TryEscape(StringBuilder text)
    {
        if (_at == _text.Length)
        {
            return false;
        }

        char kind = (char)_text[_at++];
        switch (kind)
        {
            case 'n':
                text.Append('\n');
                return true;
            case 't':
                text.Append('\t');
                return true;
            case 'r':
                text.Append('\r');
                return true;
            case 'b':
                text.Append('\b');
                return true;
            case 'f':
                text.Append('\f');
                return true;
            case 'v':
                text.Append('\v');
                return true;
            case 'x':
                return TryHex(text, 2);
            case 'u':
                return TryHex(text, 4);
            case >= '0' and <= '7':
                // Up to three digits, as far as they make a byte.
                int value = kind - '0';
                for (int i = 0; i < 2 && _at < _text.Length && _text[_at] is >= (byte)'0' and <= (byte)'7' && value < 32; i++)
                {
                    value = (value * 8) + _text[_at++] - '0';
                }

                text.Append((char)value);
                return true;
            default:
                text.Append(kind);
                return true;
        }
    }

    private bool TryHex(StringBuilder text, int digits)
    {
        int value = 0;
        for (int i = 0; i < digits; i++)
        {
            if (_at == _text.Length || !char.IsAsciiHexDigit((char)_text[_at]))
            {
                return false;
            }

            int digit = _text[_at++];
            value = (value * 16) + (digit <= '9' ? digit - '0' : (digit | 0x20) - 'a' + 10);
        }

        text.Append((char)value);
        return true;
    }

    /// <summary>The character that comes next, spaces aside; the end of the text is a zero.</summary>
    private char Next()
    {
        SkipSpaces();
        return _at < _text.Length ? (char)_text[_at] : '\0';
    }

    private bool Take(char expected)
    {
        if (Next() != expected)
        {
            return false;
        }

        _at++;
        return true;
    }

    private void SkipSpaces()
    {
        while (_at < _text.Length && _text[_at] is (byte)' ' or (byte)'\t')
        {
            _at++;
        }
    }
}
