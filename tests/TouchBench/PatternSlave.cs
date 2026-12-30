using System;
using System.Collections.Generic;
using GlieseOS.Drivers.Bench.Models;

namespace GlieseOS.Tests;

/// <summary>
/// A second device on the bench's bus: it keeps what is written to it and answers a read with
/// bytes that follow from their place, so a byte lost, doubled or out of order shows.
/// </summary>
internal sealed class PatternSlave : II2cSlave
{
    private readonly byte _address;

    public PatternSlave(byte address)
    {
        _address = address;
    }

    /// <summary>Every write the device took, in order.</summary>
    public List<byte[]> Writes { get; } = [];

    /// <summary>The byte a read gives at a place.</summary>
    public static byte At(int place)
    {
        return (byte)((place * 7) + 3);
    }

    public bool Answers(byte address)
    {
        return address == _address;
    }

    public void Write(byte address, ReadOnlySpan<byte> data)
    {
        Writes.Add(data.ToArray());
    }

    public void Read(byte address, Span<byte> data)
    {
        for (int i = 0; i < data.Length; i++)
        {
            data[i] = At(i);
        }
    }
}
