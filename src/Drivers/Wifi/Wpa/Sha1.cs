using System;

namespace GlieseOS.Drivers.Wifi.Wpa;

/// <summary>
/// SHA-1, the hash WPA2 with a passphrase works its keys out with. The kernel has no
/// library for it, so it is written here, from the standard that defines it (FIPS 180):
/// the message goes in 64 bytes at a time, and five words come out.
/// </summary>
internal sealed class Sha1
{
    /// <summary>The lengths of what comes out and of a block of what goes in.</summary>
    public const int Length = 20;
    public const int BlockLength = 64;

    /// <summary>Where the message's length, in bits, goes in its last block.</summary>
    private const int LengthAt = BlockLength - 8;

    private readonly uint[] _state = new uint[5];
    private readonly uint[] _words = new uint[80];
    private readonly byte[] _block = new byte[BlockLength];

    private int _filled;
    private ulong _taken;

    public Sha1()
    {
        Reset();
    }

    /// <summary>Starts a new message.</summary>
    public void Reset()
    {
        _state[0] = 0x67452301;
        _state[1] = 0xEFCDAB89;
        _state[2] = 0x98BADCFE;
        _state[3] = 0x10325476;
        _state[4] = 0xC3D2E1F0;
        _filled = 0;
        _taken = 0;
    }

    /// <summary>Goes on from where <paramref name="other"/> is, a message some whole blocks were taken of.</summary>
    public void GoOnFrom(Sha1 other)
    {
        other._state.CopyTo(_state, 0);
        _filled = 0;
        _taken = other._taken;
    }

    /// <summary>Takes the next bytes of the message.</summary>
    public void Add(ReadOnlySpan<byte> bytes)
    {
        _taken += (ulong)bytes.Length;
        while (bytes.Length > 0)
        {
            int fits = Math.Min(BlockLength - _filled, bytes.Length);
            bytes.Slice(0, fits).CopyTo(_block.AsSpan(_filled));
            _filled += fits;
            bytes = bytes.Slice(fits);
            if (_filled == BlockLength)
            {
                Mix();
                _filled = 0;
            }
        }
    }

    /// <summary>Ends the message and gives its hash, twenty bytes.</summary>
    public void Finish(Span<byte> hash)
    {
        // A bit, zeros up to the last eight bytes of a block, then the length in bits.
        ulong bits = _taken * 8;
        _block[_filled++] = 0x80;
        if (_filled > LengthAt)
        {
            Array.Clear(_block, _filled, BlockLength - _filled);
            Mix();
            _filled = 0;
        }

        Array.Clear(_block, _filled, LengthAt - _filled);
        for (int i = 0; i < 8; i++)
        {
            _block[LengthAt + i] = (byte)(bits >> (56 - (8 * i)));
        }

        Mix();
        for (int i = 0; i < 5; i++)
        {
            hash[i * 4] = (byte)(_state[i] >> 24);
            hash[(i * 4) + 1] = (byte)(_state[i] >> 16);
            hash[(i * 4) + 2] = (byte)(_state[i] >> 8);
            hash[(i * 4) + 3] = (byte)_state[i];
        }
    }

    /// <summary>Takes the block into the five words.</summary>
    private void Mix()
    {
        uint[] w = _words;
        for (int i = 0; i < 16; i++)
        {
            w[i] = ((uint)_block[i * 4] << 24) | ((uint)_block[(i * 4) + 1] << 16) | ((uint)_block[(i * 4) + 2] << 8) | _block[(i * 4) + 3];
        }

        for (int i = 16; i < 80; i++)
        {
            uint x = w[i - 3] ^ w[i - 8] ^ w[i - 14] ^ w[i - 16];
            w[i] = (x << 1) | (x >> 31);
        }

        uint a = _state[0];
        uint b = _state[1];
        uint c = _state[2];
        uint d = _state[3];
        uint e = _state[4];
        for (int i = 0; i < 80; i++)
        {
            uint f;
            uint k;
            if (i < 20)
            {
                f = (b & c) | (~b & d);
                k = 0x5A827999;
            }
            else if (i < 40)
            {
                f = b ^ c ^ d;
                k = 0x6ED9EBA1;
            }
            else if (i < 60)
            {
                f = (b & c) | (b & d) | (c & d);
                k = 0x8F1BBCDC;
            }
            else
            {
                f = b ^ c ^ d;
                k = 0xCA62C1D6;
            }

            uint next = ((a << 5) | (a >> 27)) + f + e + k + w[i];
            e = d;
            d = c;
            c = (b << 30) | (b >> 2);
            b = a;
            a = next;
        }

        _state[0] += a;
        _state[1] += b;
        _state[2] += c;
        _state[3] += d;
        _state[4] += e;
    }
}
