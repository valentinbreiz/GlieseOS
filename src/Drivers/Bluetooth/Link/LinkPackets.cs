using System;
using System.Collections.Generic;

namespace GlieseOS.Drivers.Bluetooth.Link;

/// <summary>
/// The packets of a link to a phone (the Core Specification, volume 3, part A): each is for a
/// channel, and is cut in pieces the chip and the air can carry. The chip has room for a few
/// pieces and says when some have left: past that room, what is to be sent waits here.
/// </summary>
internal sealed class LinkPackets
{
    /// <summary>The channels a low energy link always has: the attributes, the link's own messages and the pairing's.</summary>
    public const ushort Attributes = 4;
    public const ushort Signals = 5;
    public const ushort Pairing = 6;

    /// <summary>The longest packet that is taken, without its header.</summary>
    public const int Longest = 247;

    /// <summary>A packet's header: its length and its channel, two bytes each.</summary>
    private const int Header = 4;

    /// <summary>A link's number in the first two bytes of a piece, and in the two bits above it whether the piece goes on with a packet.</summary>
    private const int LinkMask = 0x0FFF;
    private const int PlaceShift = 12;
    private const int PlaceMask = 3;
    private const int GoesOn = 1;

    /// <summary>The most packets that wait to be sent. A phone asks one thing at a time.</summary>
    private const int MostWaiting = 32;

    private readonly HciPort _port;
    private readonly int _pieceLength;
    private readonly int _room;
    private readonly byte[] _coming = new byte[Header + Longest];
    private readonly Queue<byte[]> _waiting = new();

    private int _comingLength;
    private int _expected;
    private int _sent;
    private int _away;

    /// <param name="pieceLength">The longest piece the chip takes.</param>
    /// <param name="room">How many it has room for.</param>
    public LinkPackets(HciPort port, int pieceLength, int room)
    {
        _port = port;
        _pieceLength = pieceLength;
        _room = room;
    }

    /// <summary>The link's number, -1 while there is none.</summary>
    public int Link { get; private set; } = -1;

    /// <summary>How many packets wait for the chip to have room.</summary>
    public int Waiting => _waiting.Count;

    /// <summary>The packets that came whole, those that were dropped (too long, or cut), and those that were not sent for want of room.</summary>
    public int Taken { get; private set; }

    public int Dropped { get; private set; }

    public int Refused { get; private set; }

    public void Open(int link)
    {
        Close();
        Link = link;
    }

    /// <summary>The link is over: what was on its way is lost, and the chip's room is free again.</summary>
    public void Close()
    {
        Link = -1;
        _waiting.Clear();
        _comingLength = 0;
        _expected = 0;
        _sent = 0;
        _away = 0;
    }

    /// <summary>Takes a piece that came from the chip.</summary>
    /// <param name="packet">The piece as the port gives it, its kind first.</param>
    /// <param name="payload">What the packet it ends holds, until the next call.</param>
    /// <returns>True when it ended a packet.</returns>
    public bool TryAdd(ReadOnlySpan<byte> packet, out ushort channel, out ReadOnlySpan<byte> payload)
    {
        channel = 0;
        payload = default;
        int about = packet[1] | (packet[2] << 8);
        if ((about & LinkMask) != Link)
        {
            return false;
        }

        ReadOnlySpan<byte> piece = packet[HciPort.DataStart..];
        if (((about >> PlaceShift) & PlaceMask) != GoesOn)
        {
            Dropped += _expected != 0 ? 1 : 0;
            _comingLength = 0;
            _expected = 0;
            if (piece.Length < Header)
            {
                Dropped++;
                return false;
            }

            int whole = Header + (piece[0] | (piece[1] << 8));
            if (whole > _coming.Length)
            {
                Dropped++;
                return false;
            }

            _expected = whole;
        }

        // The rest of a packet that was dropped is not wanted either.
        if (_expected == 0)
        {
            return false;
        }

        if (_comingLength + piece.Length > _expected)
        {
            Dropped++;
            _expected = 0;
            return false;
        }

        piece.CopyTo(_coming.AsSpan(_comingLength));
        _comingLength += piece.Length;
        if (_comingLength < _expected)
        {
            return false;
        }

        channel = (ushort)(_coming[2] | (_coming[3] << 8));
        payload = _coming.AsSpan(Header, _expected - Header);
        _expected = 0;
        Taken++;
        return true;
    }

    /// <summary>Has a packet sent as soon as the chip has room.</summary>
    /// <returns>False when there is no link, or when as many wait as can.</returns>
    public bool Send(ushort channel, ReadOnlySpan<byte> payload)
    {
        if (Link < 0)
        {
            return false;
        }

        if (_waiting.Count >= MostWaiting)
        {
            Refused++;
            return false;
        }

        byte[] packet = new byte[Header + payload.Length];
        packet[0] = (byte)payload.Length;
        packet[1] = (byte)(payload.Length >> 8);
        packet[2] = (byte)channel;
        packet[3] = (byte)(channel >> 8);
        payload.CopyTo(packet.AsSpan(Header));
        _waiting.Enqueue(packet);
        return true;
    }

    /// <summary>The chip said that pieces have left.</summary>
    public void Left(int pieces)
    {
        _away = Math.Max(0, _away - pieces);
    }

    /// <summary>Gives the chip the pieces it has room for.</summary>
    /// <returns>False when the chip did not take one: nobody listens at the other end of the line.</returns>
    public bool Pump()
    {
        while (_away < _room && _waiting.TryPeek(out byte[]? packet))
        {
            int length = Math.Min(_pieceLength, packet.Length - _sent);
            int place = _sent == 0 ? 0 : GoesOn;
            if (!_port.Send((ushort)(Link | (place << PlaceShift)), packet.AsSpan(_sent, length)))
            {
                return false;
            }

            _away++;
            _sent += length;
            if (_sent == packet.Length)
            {
                _waiting.Dequeue();
                _sent = 0;
            }
        }

        return true;
    }
}
