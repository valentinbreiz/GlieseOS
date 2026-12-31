using System;

namespace GlieseOS.Drivers.Crypto;

/// <summary>
/// AES with a key of 16 bytes, one block of 16 bytes at a time (FIPS 197). An access point
/// sends the key of what it broadcasts wrapped with it, and the pairing of a phone is made of
/// it (<see cref="AesCmac"/>). What goes on the air is encrypted by the chip. The kernel has
/// no library for it. It is written for a few hundred blocks, plainly, not for speed.
/// </summary>
internal sealed class Aes128
{
    /// <summary>The lengths of a key and of a block.</summary>
    public const int KeyLength = 16;
    public const int BlockLength = 16;

    private const int Rounds = 10;

    /// <summary>The table every byte goes through, and the one that undoes it.</summary>
    private static readonly byte[] s_box = MakeBox();
    private static readonly byte[] s_unbox = Inverse(s_box);

    private readonly byte[] _keys = new byte[(Rounds + 1) * BlockLength];
    private readonly byte[] _work = new byte[BlockLength];

    public Aes128(ReadOnlySpan<byte> key)
    {
        if (key.Length != KeyLength)
        {
            throw new ArgumentException("The key is 16 bytes.", nameof(key));
        }

        // A key for each round, each word made of the one before and the one four back.
        key.CopyTo(_keys);
        byte round = 1;
        for (int at = KeyLength; at < _keys.Length; at += 4)
        {
            byte a = _keys[at - 4];
            byte b = _keys[at - 3];
            byte c = _keys[at - 2];
            byte d = _keys[at - 1];
            if (at % KeyLength == 0)
            {
                byte first = a;
                a = (byte)(s_box[b] ^ round);
                b = s_box[c];
                c = s_box[d];
                d = s_box[first];
                round = Double(round);
            }

            _keys[at] = (byte)(_keys[at - KeyLength] ^ a);
            _keys[at + 1] = (byte)(_keys[at - KeyLength + 1] ^ b);
            _keys[at + 2] = (byte)(_keys[at - KeyLength + 2] ^ c);
            _keys[at + 3] = (byte)(_keys[at - KeyLength + 3] ^ d);
        }
    }

    /// <summary>Encrypts one block in place.</summary>
    public void Encrypt(Span<byte> block)
    {
        byte[] s = _work;
        AddKey(block, 0);
        for (int round = 1; round <= Rounds; round++)
        {
            // Each byte through the table, each row turned by its number.
            for (int column = 0; column < 4; column++)
            {
                for (int row = 0; row < 4; row++)
                {
                    s[row + (4 * column)] = s_box[block[row + (4 * ((column + row) % 4))]];
                }
            }

            for (int column = 0; column < 4; column++)
            {
                int at = 4 * column;
                if (round == Rounds)
                {
                    s.AsSpan(at, 4).CopyTo(block.Slice(at));
                    continue;
                }

                byte a = s[at];
                byte b = s[at + 1];
                byte c = s[at + 2];
                byte d = s[at + 3];
                block[at] = (byte)(Double(a) ^ Double(b) ^ b ^ c ^ d);
                block[at + 1] = (byte)(a ^ Double(b) ^ Double(c) ^ c ^ d);
                block[at + 2] = (byte)(a ^ b ^ Double(c) ^ Double(d) ^ d);
                block[at + 3] = (byte)(Double(a) ^ a ^ b ^ c ^ Double(d));
            }

            AddKey(block, round);
        }
    }

    /// <summary>Decrypts one block in place.</summary>
    public void Decrypt(Span<byte> block)
    {
        byte[] s = _work;
        AddKey(block, Rounds);
        for (int round = Rounds - 1; round >= 0; round--)
        {
            for (int column = 0; column < 4; column++)
            {
                for (int row = 0; row < 4; row++)
                {
                    s[row + (4 * column)] = s_unbox[block[row + (4 * ((column - row + 4) % 4))]];
                }
            }

            s.AsSpan().CopyTo(block);
            AddKey(block, round);
            if (round == 0)
            {
                break;
            }

            for (int column = 0; column < 4; column++)
            {
                int at = 4 * column;
                byte a = block[at];
                byte b = block[at + 1];
                byte c = block[at + 2];
                byte d = block[at + 3];
                block[at] = (byte)(Times(a, 14) ^ Times(b, 11) ^ Times(c, 13) ^ Times(d, 9));
                block[at + 1] = (byte)(Times(a, 9) ^ Times(b, 14) ^ Times(c, 11) ^ Times(d, 13));
                block[at + 2] = (byte)(Times(a, 13) ^ Times(b, 9) ^ Times(c, 14) ^ Times(d, 11));
                block[at + 3] = (byte)(Times(a, 11) ^ Times(b, 13) ^ Times(c, 9) ^ Times(d, 14));
            }
        }
    }

    private void AddKey(Span<byte> block, int round)
    {
        int at = round * BlockLength;
        for (int i = 0; i < BlockLength; i++)
        {
            block[i] ^= _keys[at + i];
        }
    }

    /// <summary>Twice a byte, in the arithmetic AES is made of.</summary>
    private static byte Double(byte value)
    {
        return (byte)((value << 1) ^ ((value & 0x80) != 0 ? 0x1B : 0));
    }

    /// <summary>A byte times a small number, in the same arithmetic.</summary>
    private static byte Times(byte value, int by)
    {
        byte result = 0;
        for (; by != 0; by >>= 1)
        {
            if ((by & 1) != 0)
            {
                result ^= value;
            }

            value = Double(value);
        }

        return result;
    }

    /// <summary>The table, worked out as the standard defines it: a byte's inverse, then its bits mixed.</summary>
    private static byte[] MakeBox()
    {
        byte[] box = new byte[256];
        byte p = 1;
        byte q = 1;
        do
        {
            // p goes through every byte but 0, three times itself each step, and q is its inverse.
            p = (byte)(p ^ Double(p));
            q ^= (byte)(q << 1);
            q ^= (byte)(q << 2);
            q ^= (byte)(q << 4);
            if ((q & 0x80) != 0)
            {
                q ^= 0x09;
            }

            box[p] = (byte)(q ^ Turned(q, 1) ^ Turned(q, 2) ^ Turned(q, 3) ^ Turned(q, 4) ^ 0x63);
        }
        while (p != 1);

        box[0] = 0x63;
        return box;
    }

    private static byte Turned(byte value, int by)
    {
        return (byte)((value << by) | (value >> (8 - by)));
    }

    private static byte[] Inverse(byte[] box)
    {
        byte[] inverse = new byte[256];
        for (int i = 0; i < 256; i++)
        {
            inverse[box[i]] = (byte)i;
        }

        return inverse;
    }
}
