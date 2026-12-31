using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using GlieseOS.Drivers.Bluetooth;
using GlieseOS.Drivers.Serial;

namespace GlieseOS.Tests;

/// <summary>
/// A line that writes down what goes over it, for <see cref="Drivers.Bench.Models.LinkSession"/>
/// to play again: "w" and what the watch said, "c" and what the chip did, "p" and the
/// milliseconds the chip kept silent, when it was long.
/// </summary>
internal sealed class RecordingLine : ISerialLine
{
    private const long LongMilliseconds = 1000;

    private readonly ISerialLine _line;
    private readonly List<string> _said = [];
    private readonly List<byte> _packet = [];
    private long _last = Stopwatch.GetTimestamp();

    public RecordingLine(ISerialLine line)
    {
        _line = line;
    }

    /// <inheritdoc/>
    public uint BitsPerSecond => _line.BitsPerSecond;

    /// <inheritdoc/>
    public string Condition => _line.Condition;

    /// <inheritdoc/>
    public bool CanRun(uint bitsPerSecond)
    {
        return _line.CanRun(bitsPerSecond);
    }

    /// <inheritdoc/>
    public void Rest()
    {
        _line.Rest();
    }

    /// <inheritdoc/>
    public string? Open(uint bitsPerSecond)
    {
        return _line.Open(bitsPerSecond);
    }

    /// <inheritdoc/>
    public bool Write(ReadOnlySpan<byte> data)
    {
        _said.Add($"w {Convert.ToHexString(data)}");
        _last = Stopwatch.GetTimestamp();
        return _line.Write(data);
    }

    /// <inheritdoc/>
    public int Read(Span<byte> into)
    {
        int read = _line.Read(into);
        for (int i = 0; i < read; i++)
        {
            Hear(into[i]);
        }

        return read;
    }

    public void Save(string path)
    {
        File.WriteAllLines(path, _said);
    }

    /// <summary>Puts together the chip's packets, a line each: how they were cut is the socket's doing.</summary>
    private void Hear(byte value)
    {
        if (_packet.Count == 0)
        {
            long silent = (long)Stopwatch.GetElapsedTime(_last).TotalMilliseconds;
            if (silent >= LongMilliseconds)
            {
                _said.Add($"p {silent / 100 * 100}");
            }
        }

        _last = Stopwatch.GetTimestamp();
        _packet.Add(value);
        bool isEvent = _packet[0] == HciPort.EventPacket;
        int header = isEvent ? HciPort.EventStart : HciPort.DataStart;
        if (_packet.Count >= header && _packet.Count == header + (isEvent ? _packet[2] : _packet[3] | (_packet[4] << 8)))
        {
            _said.Add($"c {Convert.ToHexString(_packet.ToArray())}");
            _packet.Clear();
        }
    }
}
