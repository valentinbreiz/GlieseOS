// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;
using System.IO;

namespace PegasiOS.Network;

/// <summary>
/// What a download is copied into: a buffer in memory that takes so many bytes and no more. A
/// server is not trusted to say how much it sends, and what it sends past the bound stops the
/// copy. It can say how much it holds each time it takes more: how far a download is.
/// </summary>
internal sealed class BoundedBuffer : MemoryStream
{
    private readonly int _maxBytes;
    private readonly Action<int>? _written;

    /// <summary>True once more was written than the buffer takes.</summary>
    public bool Overflowed { get; private set; }

    /// <param name="maxBytes">The most bytes the buffer takes.</param>
    /// <param name="written">Called with the bytes the buffer holds, each time it took more. Null when nothing shows it.</param>
    public BoundedBuffer(int maxBytes, Action<int>? written = null)
    {
        _maxBytes = maxBytes;
        _written = written;
    }

    public override void Write(byte[] buffer, int offset, int count)
    {
        Take(count);
        base.Write(buffer, offset, count);
        _written?.Invoke((int)Length);
    }

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        Take(buffer.Length);
        base.Write(buffer);
        _written?.Invoke((int)Length);
    }

    public override void WriteByte(byte value)
    {
        Take(1);
        base.WriteByte(value);
        _written?.Invoke((int)Length);
    }

    /// <exception cref="IOException">The buffer has no room for that many bytes more.</exception>
    private void Take(int count)
    {
        if (Length + count > _maxBytes)
        {
            Overflowed = true;
            throw new IOException($"More than {_maxBytes} bytes.");
        }
    }
}
