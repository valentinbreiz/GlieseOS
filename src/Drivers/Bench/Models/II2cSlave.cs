using System;

namespace GlieseOS.Drivers.Bench.Models;

/// <summary>A device on the bench's I2C bus, as the model of the bus's controller drives it.</summary>
internal interface II2cSlave
{
    /// <summary>Whether the device acknowledges that address.</summary>
    bool Answers(byte address);

    /// <summary>The bytes of a write to the device.</summary>
    void Write(byte address, ReadOnlySpan<byte> data);

    /// <summary>Whether the device leaves the last byte of a write it took without an answer.</summary>
    bool RefusesLastByte(ReadOnlySpan<byte> data)
    {
        return false;
    }

    /// <summary>Fills a read from the device.</summary>
    void Read(byte address, Span<byte> data);
}
