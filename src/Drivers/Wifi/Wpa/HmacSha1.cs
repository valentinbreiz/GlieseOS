using System;

namespace GlieseOS.Drivers.Wifi.Wpa;

/// <summary>
/// A message's check under a key, made of two SHA-1 hashes (HMAC, RFC 2104): what only
/// someone who has the key can work out. The key is taken in once: a passphrase is turned
/// into a network's key by some eight thousand of these under the same key.
/// </summary>
internal sealed class HmacSha1
{
    /// <summary>The length of a check.</summary>
    public const int Length = Sha1.Length;

    private const byte InnerFill = 0x36;
    private const byte OuterFill = 0x5C;

    private readonly Sha1 _innerStart = new();
    private readonly Sha1 _outerStart = new();
    private readonly Sha1 _hash = new();
    private readonly byte[] _inner = new byte[Sha1.Length];

    /// <param name="key">The key; one longer than a block of SHA-1 is hashed first, as the standard says.</param>
    public HmacSha1(ReadOnlySpan<byte> key)
    {
        byte[] block = new byte[Sha1.BlockLength];
        if (key.Length > Sha1.BlockLength)
        {
            _hash.Add(key);
            _hash.Finish(block);
            _hash.Reset();
        }
        else
        {
            key.CopyTo(block);
        }

        for (int i = 0; i < block.Length; i++)
        {
            block[i] ^= InnerFill;
        }

        _innerStart.Add(block);
        for (int i = 0; i < block.Length; i++)
        {
            block[i] ^= InnerFill ^ OuterFill;
        }

        _outerStart.Add(block);
        Array.Clear(block);
        Start();
    }

    /// <summary>Starts a new message under the key.</summary>
    public void Start()
    {
        _hash.GoOnFrom(_innerStart);
    }

    /// <summary>Takes the next bytes of the message.</summary>
    public void Add(ReadOnlySpan<byte> bytes)
    {
        _hash.Add(bytes);
    }

    /// <summary>Ends the message and gives its check, twenty bytes; the next message can start.</summary>
    public void Finish(Span<byte> check)
    {
        _hash.Finish(_inner);
        _hash.GoOnFrom(_outerStart);
        _hash.Add(_inner);
        _hash.Finish(check);
        Start();
    }
}
