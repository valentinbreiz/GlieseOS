using System;
using GlieseOS.Drivers.Crypto;

namespace GlieseOS.Drivers.Wifi.Wpa;

/// <summary>
/// The way a key is sent under another key (RFC 3394): the access point wraps the key of
/// what it broadcasts with one of the keys a join works out, and the station unwraps it.
/// What is wrapped is eight bytes longer than the key, and unwrapping says whether it was
/// wrapped with the same key.
/// </summary>
internal static class AesKeyWrap
{
    /// <summary>The eight bytes of a wrapped key's blocks, and the value its first block unwraps to.</summary>
    private const int Half = 8;
    private const byte Mark = 0xA6;
    private const int Passes = 6;

    /// <summary>Wraps <paramref name="plain"/>, whole blocks of eight bytes, two at least.</summary>
    public static byte[] Wrap(ReadOnlySpan<byte> key, ReadOnlySpan<byte> plain)
    {
        if (plain.Length % Half != 0 || plain.Length < 2 * Half)
        {
            throw new ArgumentException("What is wrapped is whole blocks of eight bytes, two at least.", nameof(plain));
        }

        Aes128 aes = new(key);
        int blocks = plain.Length / Half;
        byte[] wrapped = new byte[plain.Length + Half];
        wrapped.AsSpan(0, Half).Fill(Mark);
        plain.CopyTo(wrapped.AsSpan(Half));
        byte[] work = new byte[Aes128.BlockLength];
        for (int pass = 0; pass < Passes; pass++)
        {
            for (int i = 1; i <= blocks; i++)
            {
                wrapped.AsSpan(0, Half).CopyTo(work);
                wrapped.AsSpan(i * Half, Half).CopyTo(work.AsSpan(Half));
                aes.Encrypt(work);
                Count(work, (blocks * pass) + i);
                work.AsSpan(0, Half).CopyTo(wrapped);
                work.AsSpan(Half, Half).CopyTo(wrapped.AsSpan(i * Half));
            }
        }

        return wrapped;
    }

    /// <summary>Unwraps what <see cref="Wrap"/> made.</summary>
    /// <returns>What was wrapped; null when the length is none a wrapped key has or the key is not the one it was wrapped with.</returns>
    public static byte[]? Unwrap(ReadOnlySpan<byte> key, ReadOnlySpan<byte> wrapped)
    {
        if (wrapped.Length % Half != 0 || wrapped.Length < 3 * Half)
        {
            return null;
        }

        Aes128 aes = new(key);
        int blocks = (wrapped.Length / Half) - 1;
        byte[] all = wrapped.ToArray();
        byte[] work = new byte[Aes128.BlockLength];
        for (int pass = Passes - 1; pass >= 0; pass--)
        {
            for (int i = blocks; i >= 1; i--)
            {
                all.AsSpan(0, Half).CopyTo(work);
                Count(work, (blocks * pass) + i);
                all.AsSpan(i * Half, Half).CopyTo(work.AsSpan(Half));
                aes.Decrypt(work);
                work.AsSpan(0, Half).CopyTo(all);
                work.AsSpan(Half, Half).CopyTo(all.AsSpan(i * Half));
            }
        }

        for (int i = 0; i < Half; i++)
        {
            if (all[i] != Mark)
            {
                return null;
            }
        }

        return all.AsSpan(Half).ToArray();
    }

    /// <summary>Mixes the number of a step into the first eight bytes, its high byte first.</summary>
    private static void Count(byte[] work, int step)
    {
        for (int i = 0; i < 4; i++)
        {
            work[Half - 1 - i] ^= (byte)(step >> (8 * i));
        }
    }
}
