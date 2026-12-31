using System;

namespace GlieseOS.Drivers.Serial;

/// <summary>
/// A serial line with its two flow control wires, seen from what talks to the one device at
/// its other end. Thread context, one caller at a time.
/// </summary>
internal interface ISerialLine
{
    /// <summary>The speed the line is open at, in bits a second; 0 while it is at rest.</summary>
    uint BitsPerSecond { get; }

    /// <summary>What the line's wires read and what was lost on it, for a log.</summary>
    string Condition { get; }

    /// <summary>Whether the line can run at a speed, to within what a serial line stands.</summary>
    bool CanRun(uint bitsPerSecond);

    /// <summary>Lets go of the wires. The device at the other end reads that nobody is ready to listen.</summary>
    void Rest();

    /// <summary>Opens the line at a speed, or changes the speed of an open one. What had come and was not read is dropped.</summary>
    /// <returns>Null when the line is open, else why it is not.</returns>
    string? Open(uint bitsPerSecond);

    /// <summary>Sends bytes and waits until the last has left.</summary>
    /// <returns>False when the device did not let them all leave in time.</returns>
    bool Write(ReadOnlySpan<byte> data);

    /// <summary>Takes what has come, without waiting for more.</summary>
    /// <returns>How many bytes of <paramref name="into"/> were filled.</returns>
    int Read(Span<byte> into);
}
