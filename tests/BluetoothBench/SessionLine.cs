using System;
using GlieseOS.Drivers.Bench.Models;
using GlieseOS.Drivers.Serial;

namespace GlieseOS.Tests;

/// <summary>A line with a session that is played again at its other end, on the bench's own time.</summary>
internal sealed class SessionLine(LinkSession session, FakeDelay delay) : ISerialLine
{
    /// <inheritdoc/>
    public uint BitsPerSecond => 3000000;

    /// <inheritdoc/>
    public string Condition => "a session";

    /// <inheritdoc/>
    public bool CanRun(uint bitsPerSecond)
    {
        return true;
    }

    /// <inheritdoc/>
    public void Rest()
    {
    }

    /// <inheritdoc/>
    public string? Open(uint bitsPerSecond)
    {
        return null;
    }

    /// <inheritdoc/>
    public bool Write(ReadOnlySpan<byte> data)
    {
        foreach (byte value in data)
        {
            session.Hear(value);
        }

        return true;
    }

    /// <inheritdoc/>
    public int Read(Span<byte> into)
    {
        int read = 0;
        while (read < into.Length && session.TrySay(delay.Total, out byte value))
        {
            into[read++] = value;
        }

        return read;
    }
}
