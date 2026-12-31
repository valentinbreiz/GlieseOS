using System;
using System.Collections.Generic;
using GlieseOS.Drivers.Serial;

namespace GlieseOS.Drivers.Bluetooth;

/// <summary>
/// What a Bluetooth controller is spoken to with over a serial line: the packets of the host
/// controller interface, each after a byte that says its kind (the Bluetooth Core
/// Specification, volume 4, parts A and E). Commands go one at a time, each waited for until
/// the controller says it is over. What else comes meanwhile, events and what a phone sent, is
/// kept in its order for <see cref="TryTake"/>, once <see cref="KeepsOthers"/> is set.
/// <para>
/// The line has nothing that says where a packet starts: a byte that is no kind of packet
/// where one is expected is skipped and counted, and so is a packet that stops halfway.
/// Thread context.
/// </para>
/// </summary>
internal sealed class HciPort
{
    /// <summary>The kinds of packets: a command goes, an event comes, data does both.</summary>
    public const byte CommandPacket = 0x01;
    public const byte DataPacket = 0x02;
    public const byte EventPacket = 0x04;

    /// <summary>Where the parameters of an event are in a packet that was taken, and what a link sent: after the kind and the header of each.</summary>
    public const int EventStart = 1 + EventHeader;
    public const int DataStart = 1 + DataHeader;

    /// <summary>The events that end a command: with its answer, or with a status alone.</summary>
    private const byte CommandComplete = 0x0E;
    private const byte CommandStatus = 0x0F;

    /// <summary>A command before its parameters: the kind, its number in two bytes, their length.</summary>
    private const int CommandHeader = 4;

    /// <summary>An event before its parameters: its number and their length, after the kind.</summary>
    private const int EventHeader = 2;
    private const int LongestParameters = 255;

    /// <summary>Data before its bytes: the link in two bytes, their length in two more, after the kind. No chip sends more at once than the most here.</summary>
    private const int DataHeader = 4;
    private const int LongestData = 1024;

    /// <summary>Where the status is among the parameters of the event that ends a command with an answer.</summary>
    private const int StatusPlace = 3;

    /// <summary>How often the line is read, how long the rest of a packet is waited for (past it, it was no packet), and how long another one is after one came.</summary>
    private const uint StepMicroseconds = 20;
    private const uint PauseMicroseconds = 20000;
    private const uint LullMicroseconds = 200;

    /// <summary>The most packets kept while a command is waited for.</summary>
    private const int MostKept = 64;

    private readonly ISerialLine _line;
    private readonly IDelay _delay;
    private readonly byte[] _out = new byte[1 + DataHeader + LongestData];
    private readonly byte[] _answer = new byte[LongestParameters];
    private readonly byte[] _came = new byte[64];
    private readonly Queue<byte[]> _kept = new();

    /// <summary>The packet that is coming, its kind first.</summary>
    private readonly byte[] _packet = new byte[1 + DataHeader + LongestData];

    /// <summary>How much of it is there: 0 while its kind has not come.</summary>
    private int _filled;
    private uint _pause;
    private int _cameLength;
    private int _cameRead;
    private int _answerLength;

    public HciPort(ISerialLine line, IDelay delay)
    {
        _line = line;
        _delay = delay;
    }

    /// <summary>What the controller answered the last command, after its status. It holds until the next command.</summary>
    public ReadOnlySpan<byte> Answer => _answer.AsSpan(0, _answerLength);

    /// <summary>Whether the last command was ended by the controller, be it to refuse it.</summary>
    public bool WasAnswered { get; private set; }

    /// <summary>Whether what comes while a command is waited for is kept, or only counted.</summary>
    public bool KeepsOthers { get; set; }

    /// <summary>The commands sent, the packets that ended none of them, those of these that were lost for want of room, and the bytes that were no packet.</summary>
    public int Commands { get; private set; }

    public int OtherEvents { get; private set; }

    public int Lost { get; private set; }

    public int Noise { get; private set; }

    /// <summary>The number of the last event that ended no command.</summary>
    public byte LastOtherEvent { get; private set; }

    /// <summary>Forgets a packet that had begun to come: the controller started again, or the line changed speed.</summary>
    public void Forget()
    {
        _filled = 0;
        _cameLength = 0;
        _cameRead = 0;
        _kept.Clear();
    }

    /// <summary>Sends a command and waits for the controller to say it is over.</summary>
    /// <param name="number">The command's number, its group in the six high bits.</param>
    /// <param name="parameters">Its parameters, 255 bytes at most.</param>
    /// <param name="waitMicroseconds">How long the controller is given.</param>
    /// <returns>Null when it is done, else what was wrong.</returns>
    public string? Command(ushort number, ReadOnlySpan<byte> parameters, uint waitMicroseconds)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(parameters.Length, LongestParameters);
        _answerLength = 0;
        WasAnswered = false;
        _out[0] = CommandPacket;
        _out[1] = (byte)number;
        _out[2] = (byte)(number >> 8);
        _out[3] = (byte)parameters.Length;
        parameters.CopyTo(_out.AsSpan(CommandHeader));
        Commands++;
        if (!_line.Write(_out.AsSpan(0, CommandHeader + parameters.Length)))
        {
            return $"{number:X4} not sent";
        }

        for (uint waited = 0; waited <= waitMicroseconds; waited += StepMicroseconds)
        {
            while (NextPacket())
            {
                if (!Ends(number, out byte status))
                {
                    Keep();
                    continue;
                }

                WasAnswered = true;
                return status == 0 ? null : $"{number:X4} refused ({status:X2})";
            }

            WaitStep();
        }

        return $"{number:X4} not answered";
    }

    /// <summary>Sends data on a link.</summary>
    /// <param name="link">The link's number, with in its four high bits whether this starts a packet.</param>
    /// <returns>False when the controller did not let it leave.</returns>
    public bool Send(ushort link, ReadOnlySpan<byte> data)
    {
        _out[0] = DataPacket;
        _out[1] = (byte)link;
        _out[2] = (byte)(link >> 8);
        _out[3] = (byte)data.Length;
        _out[4] = (byte)(data.Length >> 8);
        data.CopyTo(_out.AsSpan(DataStart));
        return _line.Write(_out.AsSpan(0, DataStart + data.Length));
    }

    /// <summary>Takes the oldest packet that ended no command, its kind first.</summary>
    /// <param name="more">Whether one was just taken: another is then waited for a little. The line stops the chip after a few bytes when nobody reads it, so the next packet may only start once it is read.</param>
    /// <returns>False when nothing came. A packet that has begun is waited for.</returns>
    public bool TryTake(bool more, out byte[] packet)
    {
        if (_kept.TryDequeue(out byte[]? kept))
        {
            packet = kept;
            return true;
        }

        _pause = 0;
        while (!NextPacket())
        {
            if (_filled == 0 && (!more || _pause >= LullMicroseconds))
            {
                packet = [];
                return false;
            }

            WaitStep();
        }

        packet = _packet.AsSpan(0, _filled).ToArray();
        _filled = 0;
        return true;
    }

    /// <summary>Lets a little time go, and gives up a packet that stopped halfway.</summary>
    private void WaitStep()
    {
        _delay.Wait(StepMicroseconds);
        _pause += StepMicroseconds;
        if (_filled != 0 && _pause >= PauseMicroseconds)
        {
            Noise += _filled;
            _filled = 0;
        }
    }

    /// <summary>Puts aside the packet at hand, which ended no command.</summary>
    private void Keep()
    {
        OtherEvents++;
        if (_packet[0] == EventPacket)
        {
            LastOtherEvent = _packet[1];
        }

        if (KeepsOthers)
        {
            if (_kept.Count < MostKept)
            {
                _kept.Enqueue(_packet.AsSpan(0, _filled).ToArray());
            }
            else
            {
                Lost++;
            }
        }

        _filled = 0;
    }

    /// <summary>Whether the packet at hand ends a command, and what it says of it.</summary>
    private bool Ends(ushort number, out byte status)
    {
        status = 0;
        if (_packet[0] != EventPacket)
        {
            return false;
        }

        int length = _packet[2];
        ReadOnlySpan<byte> said = _packet.AsSpan(EventStart, length);
        if (_packet[1] == CommandComplete && length > StatusPlace && (said[1] | (said[2] << 8)) == number)
        {
            status = said[StatusPlace];
            said[(StatusPlace + 1)..].CopyTo(_answer);
            _answerLength = length - StatusPlace - 1;
            _filled = 0;
            return true;
        }

        if (_packet[1] == CommandStatus && length >= 4 && (said[2] | (said[3] << 8)) == number)
        {
            status = said[0];
            _filled = 0;
            return true;
        }

        return false;
    }

    /// <summary>Puts together the next packet out of what has come. It stays at hand until <see cref="_filled"/> is put back to 0.</summary>
    /// <returns>False when it is not whole yet.</returns>
    private bool NextPacket()
    {
        while (true)
        {
            if (_cameRead == _cameLength)
            {
                _cameRead = 0;
                _cameLength = _line.Read(_came);
                if (_cameLength == 0)
                {
                    return false;
                }
            }

            _pause = 0;
            byte value = _came[_cameRead++];
            if (_filled == 0 && value != EventPacket && value != DataPacket)
            {
                Noise++;
                continue;
            }

            _packet[_filled++] = value;
            int header = _packet[0] == EventPacket ? EventStart : DataStart;
            if (_filled < header)
            {
                continue;
            }

            int length = _packet[0] == EventPacket ? _packet[2] : _packet[3] | (_packet[4] << 8);
            if (length > LongestData)
            {
                // No packet is that long: these bytes were none.
                Noise += _filled;
                _filled = 0;
                continue;
            }

            if (_filled == header + length)
            {
                return true;
            }
        }
    }
}
