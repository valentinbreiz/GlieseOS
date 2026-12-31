using System;
using System.Collections.Generic;
using System.Text;

namespace GlieseOS.Drivers.Bench.Models;

/// <summary>
/// A model of the Bluetooth half of the watch's radio chip at the end of its serial line: it
/// starts when its power pin goes high, answers the commands its driver uses, takes a
/// firmware and starts again with it. It was written from the watch's own kernel sources and
/// from the firmware's file: what the chip calls itself, and how long it takes, are made up.
/// <para>
/// It refuses: a command while it starts or prepares for a firmware, a piece of firmware it
/// was not prepared for, being turned off for less time than it needs.
/// </para>
/// </summary>
internal sealed class BluetoothChipModel : ISerialPeer
{
    private const double FirstSpeed = 115200;

    /// <summary>The first command of a host that goes on the air: the events it asks for.</summary>
    private const int FirstOfLink = 0x0C01;

    /// <summary>The command that ends a link.</summary>
    private const int EndLink = 0x0406;

    /// <summary>What a piece of a packet for the phone starts with, how long the start is, and what the packet has before the text it tells.</summary>
    private const byte LinkData = 2;
    private const int DataStart = 5;
    private const int TextStart = 7;
    private const double Heard = 0.03;

    /// <summary>What the chip takes, in microseconds: to start, to forget what it was told, to prepare, to start with a firmware.</summary>
    private const double StartTime = 80000;
    private const double ResetTime = 60000;
    private const double PrepareTime = 40000;
    private const double RestartTime = 200000;
    private const double ShortestOff = 10000;

    private static readonly byte[] s_address = [0x5E, 0x4D, 0x3C, 0x2B, 0x1A, 0x02];

    private readonly BenchLedger _ledger;
    private readonly PinControllerModel _pins;
    private readonly uint _powerPin;
    private readonly uint _wakePin;
    private readonly Func<double> _now;
    private readonly List<byte> _command = [];
    private readonly List<byte> _data = [];
    private readonly Queue<byte> _toSay = new();

    private bool _on;
    private double _turnedOff = double.NegativeInfinity;
    private double _busyUntil;
    private double _speedNext;
    private double _speed = FirstSpeed;
    private bool _prepared;
    private bool _starts;
    private bool _plays;
    private int _resetsLost;

    /// <param name="now">The time, in microseconds.</param>
    public BluetoothChipModel(BenchLedger ledger, PinControllerModel pins, uint powerPin, uint wakePin, Func<double> now)
    {
        _ledger = ledger;
        _pins = pins;
        _powerPin = powerPin;
        _wakePin = wakePin;
        _now = now;
        pins.Changed += OnPin;
    }

    /// <summary>Asked, as the chip is turned on, whether the host says it is ready.</summary>
    public Func<bool> HostIsReady { get; set; } = static () => false;

    /// <summary>A chip that answers nothing, one that never lets a byte come, and one that answers only when it starts with a host that is ready.</summary>
    public bool Silent { get; set; }

    public bool NeverReady { get; set; }

    public bool WaitsForReadyHost { get; set; }

    /// <summary>How many times it does not answer its first question.</summary>
    public int LosesResets { get; set; }

    /// <summary>The speeds it refuses, bytes it says the first time it starts that are no packet, and an event nobody asked for before its next answer.</summary>
    public uint[] RefusedSpeeds { get; set; } = [];

    public byte[] SaysAsItStarts { get; set; } = [];

    public byte[] EventBeforeAnswer { get; set; } = [];

    /// <summary>Whether it refuses with a status alone in place of an answer, and what it says right after it was told to start its firmware.</summary>
    public bool RefusesByStatus { get; set; }

    public byte[] SaysAfterFirmware { get; set; } = [];

    /// <summary>The piece of firmware it refuses, from 1; one it never answers; and a firmware it does not start with.</summary>
    public int RefusesPiece { get; set; }

    public int LosesPiece { get; set; }

    public bool DiesOfFirmware { get; set; }

    /// <summary>A link with a phone to play once the firmware runs and the host has it on the air; null for none.</summary>
    public LinkSession? Session { get; set; }

    /// <summary>
    /// The commands heard once that link was played to its end, a number and its parameters
    /// each. They are all taken, and the phone of the link leaves when it is told to.
    /// </summary>
    public List<string> AfterSession { get; } = [];

    /// <summary>What the phone of that link was told since, as text.</summary>
    public string Told { get; private set; } = string.Empty;

    /// <summary>What the host did: the times it turned the chip on, the pieces of firmware, their bytes, and those heard at a wrong speed.</summary>
    public int TurnedOn { get; private set; }

    public int Pieces { get; private set; }

    public List<byte> Written { get; } = [];

    public int Garbled { get; private set; }

    public bool StartedWithReadyHost { get; private set; }

    public bool RunsFirmware { get; private set; }

    public bool IsOn => _on;

    /// <inheritdoc/>
    public bool IsReady => _on && !NeverReady && _pins.DrivesHigh(_wakePin);

    /// <inheritdoc/>
    public double Speed => _on ? _speed : 0;

    /// <inheritdoc/>
    public void Hear(byte value, double speed)
    {
        if (!_on)
        {
            return;
        }

        if (_now() < _busyUntil)
        {
            _ledger.Violation("bluetooth: spoken to while it starts, forgets or prepares");
            return;
        }

        if (Math.Abs((speed / _speed) - 1) > Heard)
        {
            Garbled++;
            return;
        }

        if (_plays && Session is { IsOver: false })
        {
            Session.Hear(value);
            return;
        }

        if (_plays && (value == LinkData || _data.Count != 0) && _command.Count == 0)
        {
            HearData(value);
            return;
        }

        if (_command.Count == 0 && value != 1)
        {
            _ledger.Violation($"bluetooth: 0x{value:X2} where a command starts");
            return;
        }

        _command.Add(value);
        if (_command.Count >= 4 && _command.Count == 4 + _command[3])
        {
            if (Session is not null && RunsFirmware && (_command[1] | (_command[2] << 8)) == FirstOfLink)
            {
                _plays = true;
                _command.ForEach(Session.Hear);
                _command.Clear();
                return;
            }

            byte[] parameters = _command.GetRange(4, _command[3]).ToArray();
            int number = _command[1] | (_command[2] << 8);
            _command.Clear();
            if (_plays)
            {
                RunAfterSession(number, parameters);
                return;
            }

            Run(number, parameters);
        }
    }

    /// <inheritdoc/>
    public bool TrySay(double at, out byte value)
    {
        if (_on && _plays && Session is { IsOver: false })
        {
            return Session.TrySay(at, out value);
        }

        if (!_on || !_toSay.TryDequeue(out value))
        {
            value = 0;
            return false;
        }

        // The answer to a change of speed leaves whole at the old one, and the one to a
        // firmware's start before the chip starts again.
        if (_toSay.Count == 0 && _speedNext != 0)
        {
            _speed = _speedNext;
            _speedNext = 0;
        }

        if (_toSay.Count == 0 && _starts)
        {
            _starts = false;
            RunsFirmware = true;
            Begin(at + RestartTime);
        }

        return true;
    }

    private void OnPin(uint pin)
    {
        if (pin != _powerPin || _pins.DrivesHigh(_powerPin) == _on)
        {
            return;
        }

        _on = !_on;
        _starts = false;
        _plays = false;
        _command.Clear();
        _toSay.Clear();
        if (!_on)
        {
            _turnedOff = _now();
            return;
        }

        if (_now() - _turnedOff < ShortestOff)
        {
            _ledger.Violation("bluetooth: the chip was not off long enough to be turned on");
        }

        TurnedOn++;
        StartedWithReadyHost = HostIsReady();
        RunsFirmware = false;
        Begin(_now() + StartTime);
        foreach (byte value in SaysAsItStarts)
        {
            _toSay.Enqueue(value);
        }

        SaysAsItStarts = [];
    }

    private void Begin(double until)
    {
        _speed = FirstSpeed;
        _speedNext = 0;
        _prepared = false;
        _busyUntil = until;
    }

    private void Run(int number, byte[] parameters)
    {
        if (Silent || (WaitsForReadyHost && !StartedWithReadyHost) || (DiesOfFirmware && RunsFirmware))
        {
            return;
        }

        foreach (byte value in EventBeforeAnswer)
        {
            _toSay.Enqueue(value);
        }

        EventBeforeAnswer = [];
        switch (number)
        {
            case 0x0C03:
                if (_resetsLost < LosesResets)
                {
                    _resetsLost++;
                    break;
                }

                Answer(number, 0);
                _busyUntil = _now() + ResetTime;
                break;
            case 0x1001:
                Answer(number, 0, RunsFirmware ? [0x0C, 0x86, 0x04, 0x0C, 0x0F, 0x00, 0x19, 0x61] : [0x0C, 0x00, 0x00, 0x0C, 0x0F, 0x00, 0x19, 0x61]);
                break;
            case 0x0C14:
                byte[] name = new byte[248];
                Encoding.ASCII.GetBytes(RunsFirmware ? "model with a firmware" : "model", name);
                Answer(number, 0, name);
                break;
            case 0x1009:
                Answer(number, 0, s_address);
                break;
            case 0xFC18:
                uint speed = BitConverter.ToUInt32(parameters, 2);
                bool taken = parameters.Length == 6 && Array.IndexOf(RefusedSpeeds, speed) < 0;
                if (!taken && RefusesByStatus)
                {
                    foreach (byte value in new byte[] { 0x04, 0x0F, 0x04, 0x12, 0x01, (byte)number, (byte)(number >> 8) })
                    {
                        _toSay.Enqueue(value);
                    }

                    break;
                }

                Answer(number, taken ? (byte)0 : (byte)0x12);
                _speedNext = taken ? speed : 0;
                break;
            case 0xFC2E:
                Answer(number, 0);
                _prepared = true;
                _busyUntil = _now() + PrepareTime;
                break;
            case 0xFC4C:
                Take(number, parameters);
                break;
            case 0xFC4E:
                if (!_prepared)
                {
                    _ledger.Violation("bluetooth: a firmware was started that was not given");
                }

                Answer(number, 0);
                foreach (byte value in SaysAfterFirmware)
                {
                    _toSay.Enqueue(value);
                }

                _starts = true;
                break;
            default:
                Answer(number, 1);
                break;
        }
    }

    private void RunAfterSession(int number, byte[] parameters)
    {
        AfterSession.Add($"{number:X4} {Convert.ToHexString(parameters)}");
        if (number != EndLink)
        {
            Answer(number, 0);
            return;
        }

        // It is told that the command is under way, then that the link is over, as its host asked.
        foreach (byte value in new byte[] { 4, 0x0F, 4, 0, 1, (byte)number, (byte)(number >> 8), 4, 0x05, 4, 0, parameters[0], parameters[1], 0x16 })
        {
            _toSay.Enqueue(value);
        }
    }

    /// <summary>A byte of a packet for the phone, which leaves as soon as it is whole. The packets of the bench are of one piece.</summary>
    private void HearData(byte value)
    {
        _data.Add(value);
        if (_data.Count < DataStart || _data.Count < DataStart + _data[3])
        {
            return;
        }

        Told += Encoding.ASCII.GetString(_data.GetRange(DataStart + TextStart, _data.Count - DataStart - TextStart).ToArray());
        foreach (byte said in new byte[] { 4, 0x13, 5, 1, _data[1], (byte)(_data[2] & 0x0F), 1, 0 })
        {
            _toSay.Enqueue(said);
        }

        _data.Clear();
    }

    private void Take(int number, byte[] parameters)
    {
        Pieces++;
        if (!_prepared)
        {
            _ledger.Violation("bluetooth: a piece of firmware came with the chip not prepared for it");
        }

        if (Pieces == LosesPiece)
        {
            return;
        }

        if (Pieces == RefusesPiece)
        {
            Answer(number, 0x12);
            return;
        }

        Written.AddRange(parameters);
        Answer(number, 0);
    }

    private void Answer(int number, byte status, params byte[] rest)
    {
        _toSay.Enqueue(4);
        _toSay.Enqueue(0x0E);
        _toSay.Enqueue((byte)(4 + rest.Length));
        _toSay.Enqueue(1);
        _toSay.Enqueue((byte)number);
        _toSay.Enqueue((byte)(number >> 8));
        _toSay.Enqueue(status);
        foreach (byte value in rest)
        {
            _toSay.Enqueue(value);
        }
    }
}
