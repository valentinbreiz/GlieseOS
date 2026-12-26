using System;

namespace GlieseOS.Drivers.Wifi;

/// <summary>
/// The chip's settings, as its firmware finds them at the top of its memory: the lines of
/// the settings file ("name=value", one a line) one after the other, each ended by a zero,
/// then zeros. A line's end, and anything from a "#" to it, is not part of a setting.
/// </summary>
internal static class BcmSettings
{
    /// <summary>The longest settings file taken.</summary>
    public const int LongestFile = 32 * 1024;

    /// <summary>Packs a settings file as it is written to the chip.</summary>
    /// <param name="file">The file's bytes.</param>
    /// <param name="count">How many settings it holds.</param>
    /// <returns>The bytes to write, a multiple of four of them; empty for a file with no setting, or too long.</returns>
    public static byte[] Pack(ReadOnlySpan<byte> file, out int count)
    {
        count = 0;
        if (file.Length == 0 || file.Length >= LongestFile)
        {
            return [];
        }

        byte[] packed = new byte[file.Length + 8];
        int length = 0;
        int column = 0;
        bool comment = false;
        for (int i = 0; i < file.Length; i++)
        {
            byte c = file[i];
            if (c == (byte)'\r' || (comment && c != (byte)'\n'))
            {
                continue;
            }

            comment = false;
            if (c == (byte)'#')
            {
                comment = true;
                continue;
            }

            if (c == (byte)'\n')
            {
                if (column != 0)
                {
                    packed[length++] = 0;
                    column = 0;
                    count++;
                }

                continue;
            }

            packed[length++] = c;
            column++;
        }

        // A last line with no end is a setting too.
        if (column != 0)
        {
            count++;
        }

        if (length == 0)
        {
            return [];
        }

        // Filled up to four bytes, then one zero more, and the whole to four again.
        int whole = ((length + 3) & ~3) + 4;
        byte[] written = new byte[whole];
        Array.Copy(packed, written, length);
        return written;
    }

    /// <summary>
    /// The word the firmware finds in the last four bytes of its memory: how many 32-bit
    /// words of settings lie under it, with its complement above for a check.
    /// </summary>
    public static uint LengthToken(uint bytes)
    {
        uint words = bytes / 4;
        return (~words << 16) | (words & 0xFFFF);
    }

    /// <summary>Whether a word read where the token was written is still a token: the firmware replaces it once it runs.</summary>
    public static bool IsLengthToken(uint word)
    {
        return ((~word >> 16) & 0xFFFF) == (word & 0xFFFF);
    }
}
