using System;
using GlieseOS.Drivers.Serial;

namespace GlieseOS.Drivers.Bluetooth;

/// <summary>
/// What a Bluetooth controller is spoken to with over a serial line: the packets of the host
/// controller interface, each after a byte that says its kind (the Bluetooth Core
/// Specification, volume 4, parts A and E). Here are its commands, one at a time, each
/// waited for until the controller says it is over. Without a link nothing else is sent.
/// <para>
/// The line has nothing that says where a packet starts: a byte that is no kind of packet
/// where one is expected is skipped and counted, and so is a packet that stops halfway.
/// Thread context.
/// </para>
/// </summary>
internal sealed class HciPort
{
    /// <summary>The kinds of packets: a command goes, an event comes.</summary>
    private const byte CommandPacket = 0x01;
    private const byte EventPacket = 0x04;

    /// <summary>The events that end a command: with its answer, or with a status alone.</summary>
    private const byte CommandComplete = 0x0E;
    private const byte CommandStatus = 0x0F;

    /// <summary>A command before its parameters: the kind, its number in two bytes, their length.</summary>
    private const int CommandHeader = 4;

    /// <summary>An event before its parameters: its number and their length, after the kind.</summary>
    private const int EventHeader = 2;
    private const int LongestParameters = 255;

    /// <summary>Where the status is among the parameters of the event that ends a command with an answer.</summary>
    private const int StatusPlace = 3;

    /// <summary>How often the line is read, and how long the rest of a packet is waited for: past it, it was no packet.</summary>
    private const uint StepMicroseconds = 20;
    private const uint PauseMicroseconds = 20000;

    private readonly ISerialLine _line;
    private readonly IDelay _delay;
    private readonly byte[] _command = new byte[CommandHeader + LongestParameters];
    private readonly byte[] _event = new byte[EventHeader + LongestParameters];
    private readonly byte[] _came = new byte[64];

    /// <summary>How much of an event is there: -1 while its kind has not come.</summary>
    private int _filled = -1;
    private uint _pause;
    private int _cameLength;
    private int _cameRead;
    private int _answerStart;
    private int _answerLength;

    public HciPort(ISerialLine line, IDelay delay)
    {
        _line = line;
        _delay = delay;
    }

    /// <summary>What the controller answered the last command, after its status. It holds until the next command.</summary>
    public ReadOnlySpan<byte> Answer => _event.AsSpan(_answerStart, _answerLength);

    /// <summary>The commands sent, the events that ended none of them, and the bytes that were no packet.</summary>
    public int Commands { get; private set; }

    public int OtherEvents { get; private set; }

    public int Noise { get; private set; }

    /// <summary>The number of the last event that ended no command.</summary>
    public byte LastOtherEvent { get; private set; }

    /// <summary>Forgets a packet that had begun to come: the controller started again, or the line changed speed.</summary>
    public void Forget()
    {
        _filled = -1;
        _cameLength = 0;
        _cameRead = 0;
    }

    /// <summary>Sends a command and waits for the controller to say it is over.</summary>
    /// <param name="number">The command's number, its group in the six high bits.</param>
    /// <param name="parameters">Its parameters, 255 bytes at most.</param>
    /// <param name="waitMicroseconds">How long the controller is given.</param>
    /// <returns>Null when it is done, else what was wrong.</returns>
    public string? Command(ushort number, ReadOnlySpan<byte> parameters, uint waitMicroseconds)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(parameters.Length, LongestParameters);
        _answerStart = 0;
        _answerLength = 0;
        _command[0] = CommandPacket;
        _command[1] = (byte)number;
        _command[2] = (byte)(number >> 8);
        _command[3] = (byte)parameters.Length;
        parameters.CopyTo(_command.AsSpan(CommandHeader));
        Commands++;
        if (!_line.Write(_command.AsSpan(0, CommandHeader + parameters.Length)))
        {
            return $"{number:X4} not sent";
        }

        for (uint waited = 0; waited <= waitMicroseconds; waited += StepMicroseconds)
        {
            while (NextEvent())
            {
                if (!Ends(number, out byte status))
                {
                    OtherEvents++;
                    LastOtherEvent = _event[0];
                    continue;
                }

                return status == 0 ? null : $"{number:X4} refused ({status:X2})";
            }

            _delay.Wait(StepMicroseconds);
            _pause += StepMicroseconds;
            if (_filled >= 0 && _pause >= PauseMicroseconds)
            {
                Noise += 1 + _filled;
                _filled = -1;
            }
        }

        return $"{number:X4} not answered";
    }

    /// <summary>Whether the event at hand ends a command, and what it says of it.</summary>
    private bool Ends(ushort number, out byte status)
    {
        status = 0;
        int length = _event[1];
        ReadOnlySpan<byte> said = _event.AsSpan(EventHeader, length);
        if (_event[0] == CommandComplete && length > StatusPlace && (said[1] | (said[2] << 8)) == number)
        {
            status = said[StatusPlace];
            _answerStart = EventHeader + StatusPlace + 1;
            _answerLength = length - StatusPlace - 1;
            return true;
        }

        if (_event[0] == CommandStatus && length >= 4 && (said[2] | (said[3] << 8)) == number)
        {
            status = said[0];
            return true;
        }

        return false;
    }

    /// <summary>Puts together the next event out of what has come.</summary>
    /// <returns>False when it is not whole yet.</returns>
    private bool NextEvent()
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
            if (_filled < 0)
            {
                if (value == EventPacket)
                {
                    _filled = 0;
                }
                else
                {
                    Noise++;
                }

                continue;
            }

            _event[_filled++] = value;
            if (_filled >= EventHeader && _filled == EventHeader + _event[1])
            {
                _filled = -1;
                return true;
            }
        }
    }
}
