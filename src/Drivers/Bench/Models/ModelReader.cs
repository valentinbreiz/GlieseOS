using System;
using System.Collections.Generic;

namespace GlieseOS.Drivers.Bench.Models;

/// <summary>
/// A machine of the bench's network that reads what the watch says on a port: it connects
/// (TCP), takes every byte until the watch closes, and closes its side. It holds the segments
/// alone; <see cref="ModelRouter"/>, whose address it has, carries them. It is told nothing
/// again and asks for nothing again: on the bench no packet is lost, and one that is not the
/// next goes to the ledger.
/// </summary>
internal sealed class ModelReader
{
    /// <summary>The most bytes it takes in a segment: a packet is then as long as one can be.</summary>
    public const int LongestCarried = 1460;

    private const int HeaderLength = 20;
    private const int OwnPort = 40123;
    private const uint OwnStart = 7000;
    private const ushort Window = 0xFFFF;
    private const byte Last = 0x01;
    private const byte First = 0x02;
    private const byte Reset = 0x04;
    private const byte Acknowledges = 0x10;

    private readonly BenchLedger _ledger;
    private readonly int _port;
    private readonly List<byte> _taken = [];
    private uint _own = OwnStart;
    private uint _next;
    private bool _open;
    private volatile bool _ended;

    /// <param name="port">The watch's port.</param>
    public ModelReader(BenchLedger ledger, int port)
    {
        _ledger = ledger;
        _port = port;
    }

    /// <summary>Whether the watch closed the connection, or refused it: nothing changes from there on.</summary>
    public bool Ended => _ended;

    /// <summary>Whether the watch refused the connection, or cut it.</summary>
    public bool WasCut { get; private set; }

    /// <summary>The segments that carried something, and the longest.</summary>
    public int Segments { get; private set; }

    public int Longest { get; private set; }

    /// <summary>What the watch said. Read it once <see cref="Ended"/> is true.</summary>
    public byte[] Taken => _taken.ToArray();

    /// <summary>The segment that asks for the connection, with the longest one it takes.</summary>
    public byte[] Open()
    {
        byte[] segment = Segment(First, [2, 4, LongestCarried >> 8, LongestCarried & 0xFF]);
        _own++;
        return segment;
    }

    /// <summary>Whether a segment is from the watch's port to this machine's.</summary>
    public bool IsFor(ReadOnlySpan<byte> segment)
    {
        return segment.Length >= HeaderLength && Read(segment, 0) == _port && Read(segment, 2) == OwnPort;
    }

    /// <summary>Takes a segment of the watch's, whose sum checked.</summary>
    /// <returns>The segment it answers with; null when it answers nothing.</returns>
    public byte[]? Take(ReadOnlySpan<byte> segment)
    {
        int header = (segment[12] >> 4) * 4;
        byte flags = segment[13];
        if (header < HeaderLength || header > segment.Length)
        {
            _ledger.Violation($"wifi reader: a segment of {segment.Length} bytes with a header of {header}");
            return null;
        }

        if ((flags & Reset) != 0)
        {
            WasCut = true;
            _ended = true;
            return null;
        }

        uint number = ((uint)Read(segment, 4) << 16) | (uint)Read(segment, 6);
        uint acknowledged = ((uint)Read(segment, 8) << 16) | (uint)Read(segment, 10);
        ReadOnlySpan<byte> carried = segment.Slice(header);
        if ((flags & First) != 0)
        {
            if (_open || (flags & Acknowledges) == 0 || acknowledged != _own || carried.Length != 0)
            {
                _ledger.Violation($"wifi reader: an answer to the connection that acknowledges {acknowledged} for {_own}, with flags {flags:X}");
                return null;
            }

            _open = true;
            _next = number + 1;
            return Segment(Acknowledges, []);
        }

        if (_ended || (carried.Length == 0 && (flags & Last) == 0))
        {
            // An acknowledgment alone: of the connection's end, or of nothing.
            return null;
        }

        if (!_open || number != _next || carried.Length > LongestCarried)
        {
            _ledger.Violation($"wifi reader: {carried.Length} bytes at {number} when {_next} was the next, the connection {(_open ? "open" : "not open")}");
            return null;
        }

        if (carried.Length != 0)
        {
            _taken.AddRange(carried.ToArray());
            _next += (uint)carried.Length;
            Segments++;
            Longest = Math.Max(Longest, carried.Length);
        }

        if ((flags & Last) == 0)
        {
            return Segment(Acknowledges, []);
        }

        _next++;
        byte[] close = Segment(Last | Acknowledges, []);
        _own++;
        _ended = true;
        return close;
    }

    private byte[] Segment(byte flags, byte[] options)
    {
        byte[] segment = new byte[HeaderLength + options.Length];
        Write(segment, 0, OwnPort);
        Write(segment, 2, (ushort)_port);
        Write(segment, 4, (ushort)(_own >> 16));
        Write(segment, 6, (ushort)_own);
        Write(segment, 8, (ushort)(_next >> 16));
        Write(segment, 10, (ushort)_next);
        segment[12] = (byte)(segment.Length / 4 << 4);
        segment[13] = flags;
        Write(segment, 14, Window);
        options.CopyTo(segment, HeaderLength);
        return segment;
    }

    private static int Read(ReadOnlySpan<byte> bytes, int at)
    {
        return (bytes[at] << 8) | bytes[at + 1];
    }

    private static void Write(byte[] bytes, int at, ushort value)
    {
        bytes[at] = (byte)(value >> 8);
        bytes[at + 1] = (byte)value;
    }
}
