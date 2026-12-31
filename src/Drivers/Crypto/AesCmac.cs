using System;

namespace GlieseOS.Drivers.Crypto;

/// <summary>The check AES makes of a message of any length, 16 bytes nobody without the key can make (RFC 4493).</summary>
internal static class AesCmac
{
    public const int Length = Aes128.BlockLength;

    /// <summary>What a bit pushed out of a block comes back as.</summary>
    private const byte Carried = 0x87;

    /// <param name="key">16 bytes.</param>
    /// <param name="mac">Gets the 16 bytes of the check.</param>
    public static void Compute(ReadOnlySpan<byte> key, ReadOnlySpan<byte> message, Span<byte> mac)
    {
        Aes128 cipher = new(key);

        // The last block is mixed with a key of its own: one for a full block, another for one
        // that had to be filled.
        Span<byte> last = stackalloc byte[Length];
        last.Clear();
        cipher.Encrypt(last);
        Double(last);
        int whole = message.IsEmpty ? 0 : (message.Length - 1) / Length;
        ReadOnlySpan<byte> rest = message[(whole * Length)..];
        if (rest.Length < Length)
        {
            Double(last);
            last[rest.Length] ^= 0x80;
        }

        Mix(last, rest);

        Span<byte> state = stackalloc byte[Length];
        state.Clear();
        for (int i = 0; i < whole; i++)
        {
            Mix(state, message.Slice(i * Length, Length));
            cipher.Encrypt(state);
        }

        Mix(state, last);
        cipher.Encrypt(state);
        state.CopyTo(mac);
    }

    private static void Mix(Span<byte> into, ReadOnlySpan<byte> with)
    {
        for (int i = 0; i < with.Length; i++)
        {
            into[i] ^= with[i];
        }
    }

    /// <summary>Moves a block's bits one place up.</summary>
    private static void Double(Span<byte> block)
    {
        bool pushed = (block[0] & 0x80) != 0;
        for (int i = 0; i < block.Length - 1; i++)
        {
            block[i] = (byte)((block[i] << 1) | (block[i + 1] >> 7));
        }

        block[^1] = (byte)((block[^1] << 1) ^ (pushed ? Carried : 0));
    }
}
