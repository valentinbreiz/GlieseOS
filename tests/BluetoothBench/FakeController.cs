using System;
using System.Collections.Generic;
using System.Linq;
using GlieseOS.Drivers.Bluetooth.Link;
using GlieseOS.Drivers.Serial;

namespace GlieseOS.Tests;

/// <summary>
/// A controller that says what a check has it say, at the other end of a line: it answers
/// each command, keeps what the watch sent on the link, and counts the pieces it was given
/// past the room it has.
/// </summary>
internal sealed class FakeController : ISerialLine
{
    public const ushort Handle = 0x0040;

    private readonly Queue<byte> _toSay = new();
    private readonly List<byte> _packet = [];
    private readonly Random _random = new(4381);
    private int _away;

    /// <summary>The status a command is answered with, for the ones that are refused, and the ones that are not answered.</summary>
    public Dictionary<ushort, byte> Statuses { get; } = [];

    public HashSet<ushort> Unanswered { get; } = [];

    /// <summary>The command a phone comes during, just before its answer; 0 for none.</summary>
    public ushort ComesBeforeAnswer { get; set; }

    /// <summary>The room it has: pieces of a length, and how many.</summary>
    public ushort PieceLength { get; set; } = 27;

    public byte Room { get; set; } = 4;

    /// <summary>The room it has for the older Bluetooth, which is for both when it has none for low energy.</summary>
    public (ushort PieceLength, byte Room) Shared { get; set; }

    /// <summary>Whether it says at once that a piece has left.</summary>
    public bool SaysLeft { get; set; } = true;

    /// <summary>What the watch did: its commands with their parameters, its packets with their channel, its longest piece, the pieces past the room.</summary>
    public List<(ushort Number, byte[] Parameters)> Commands { get; } = [];

    public List<(ushort Channel, byte[] Payload)> Sent { get; } = [];

    public int LongestPiece { get; private set; }

    public int PastTheRoom { get; private set; }

    /// <inheritdoc/>
    public uint BitsPerSecond => 3000000;

    /// <inheritdoc/>
    public string Condition => "a fake controller";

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

    /// <summary>The parameters the watch gave a command the last time, null when it never gave it.</summary>
    public byte[]? Last(ushort number)
    {
        return Commands.LastOrDefault(command => command.Number == number).Parameters;
    }

    /// <inheritdoc/>
    public int Read(Span<byte> into)
    {
        int read = 0;
        while (read < into.Length && _toSay.TryDequeue(out byte value))
        {
            into[read++] = value;
        }

        return read;
    }

    /// <inheritdoc/>
    public bool Write(ReadOnlySpan<byte> data)
    {
        if (data[0] == 1)
        {
            OnCommand((ushort)(data[1] | (data[2] << 8)), data[4..].ToArray());
            return true;
        }

        ReadOnlySpan<byte> piece = data[5..];
        LongestPiece = Math.Max(LongestPiece, piece.Length);
        PastTheRoom += ++_away > Room ? 1 : 0;
        if ((data[2] >> 4) == 0)
        {
            _packet.Clear();
        }

        _packet.AddRange(piece);
        if (_packet.Count >= 4 && _packet.Count == 4 + (_packet[0] | (_packet[1] << 8)))
        {
            Sent.Add(((ushort)(_packet[2] | (_packet[3] << 8)), _packet.Skip(4).ToArray()));
        }

        if (SaysLeft)
        {
            Left();
        }

        return true;
    }

    /// <summary>Says bytes as they are.</summary>
    public void Say(params ReadOnlySpan<byte> bytes)
    {
        foreach (byte value in bytes)
        {
            _toSay.Enqueue(value);
        }
    }

    public void SayEvent(byte number, params ReadOnlySpan<byte> parameters)
    {
        Say(4, number, (byte)parameters.Length);
        Say(parameters);
    }

    /// <summary>Says that the pieces it was given have left.</summary>
    public void Left()
    {
        SayEvent(0x13, 1, (byte)Handle, Handle >> 8, (byte)_away, 0);
        _away = 0;
    }

    /// <summary>A phone is there.</summary>
    public void Connect()
    {
        SayEvent(0x3E, 0x01, 0, (byte)Handle, Handle >> 8, 1, 1, 0xF0, 0xF1, 0xF2, 0xF3, 0xF4, 0xC5, 0x18, 0, 0, 0, 0x2A, 0, 0);
    }

    public void Disconnect()
    {
        _away = 0;
        SayEvent(0x05, 0, (byte)Handle, Handle >> 8, 0x13);
    }

    /// <summary>The phone sends a packet, in pieces.</summary>
    public void Send(ushort channel, byte[] payload, int pieceLength = 27)
    {
        byte[] packet = [(byte)payload.Length, (byte)(payload.Length >> 8), (byte)channel, (byte)(channel >> 8), .. payload];
        for (int at = 0; at < packet.Length; at += pieceLength)
        {
            SendPiece(at != 0, packet.AsSpan(at, Math.Min(pieceLength, packet.Length - at)));
        }
    }

    public void SendPiece(bool goesOn, ReadOnlySpan<byte> piece, ushort handle = Handle)
    {
        Say(2, (byte)handle, (byte)((handle >> 8) | (goesOn ? 0x10 : 0x20)), (byte)piece.Length, (byte)(piece.Length >> 8));
        Say(piece);
    }

    /// <summary>The last packet the watch sent on a channel, null for none.</summary>
    public byte[]? LastOn(ushort channel)
    {
        return Sent.LastOrDefault(sent => sent.Channel == channel).Payload;
    }

    private void OnCommand(ushort number, byte[] parameters)
    {
        Commands.Add((number, parameters));
        if (Unanswered.Contains(number))
        {
            return;
        }

        if (number == ComesBeforeAnswer)
        {
            Connect();
        }

        byte status = Statuses.GetValueOrDefault(number);
        if (number == 0x0406)
        {
            SayEvent(0x0F, status, 1, (byte)number, (byte)(number >> 8));
            return;
        }

        byte[] rest = [];
        if (number == 0x2002)
        {
            rest = [(byte)PieceLength, (byte)(PieceLength >> 8), Room];
        }
        else if (number == 0x1005)
        {
            rest = [(byte)Shared.PieceLength, (byte)(Shared.PieceLength >> 8), 64, Shared.Room, 0, 1, 0];
        }
        else if (number == 0x2018)
        {
            rest = new byte[8];
            _random.NextBytes(rest);
        }

        SayEvent(0x0E, [1, (byte)number, (byte)(number >> 8), status, .. rest]);
    }
}
