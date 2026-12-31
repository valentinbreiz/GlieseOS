using System;
using System.Buffers.Binary;
using System.Collections.Generic;

namespace GlieseOS.Drivers.Bench.Models;

/// <summary>
/// A model of the Cirrus Logic CS40L26 on its I2C bus: its registers, its processor's mailbox, the
/// sleep that makes it forget its settings, and what it vibrated. It was written from the same
/// documents as the driver and is no proof of the hardware.
/// <para>
/// It refuses what a watch would not forgive: a vibration while the chip would draw more than the
/// watch allows, or while its clock follows an outside one, a command over one that was not taken,
/// and a register it has no model of.
/// </para>
/// </summary>
internal sealed class VibratorChipModel : II2cSlave
{
    private const byte Address = 0x43;

    private const uint Device = 0x0000;
    private const uint RevisionRegister = 0x0004;
    private const uint Blocks = 0x201C;
    private const uint ClockInput = 0x2C04;
    private const uint ClockDetection = 0x2C28;
    private const uint BoostVoltage = 0x3800;
    private const uint BoostControl = 0x3804;
    private const uint BoostCurrent = 0x3808;
    private const uint BatteryGuard = 0x6404;
    private const uint Events = 0x10010;
    private const uint Mailbox = 0x13020;
    private const uint ProgramState = 0x02800FA8;
    private const uint FirstPinEffect = 0x02806FC4;
    private const uint SecondPinEffect = 0x02806FC8;
    private const uint BuzzFrequency = 0x02807008;
    private const uint BuzzLevel = 0x0280700C;
    private const uint BuzzUnits = 0x02807010;

    private const uint StayAwake = 0x02000003;
    private const uint MaySleep = 0x02000004;
    private const uint StopVibrating = 0x05000000;
    private const uint Buzz = 0x01800080;

    /// <summary>The settings, which sleep and a restart put back, as the chip has them then. The figures of three of them are made up.</summary>
    private static readonly Dictionary<uint, uint> s_settings = new()
    {
        [Blocks] = 0x00000210,
        [ClockInput] = 0x00000010,
        [ClockDetection] = 0x00000001,
        [BoostVoltage] = 0xAA,
        [BoostControl] = 0x00000001,
        [BoostCurrent] = 0x4A,
        [BatteryGuard] = 0x0AA10005,
    };

    /// <summary>The memory of the processor, which sleep keeps.</summary>
    private static readonly Dictionary<uint, uint> s_memory = new()
    {
        [FirstPinEffect] = 0x01,
        [SecondPinEffect] = 0x02,
        [BuzzFrequency] = 0xA5,
        [BuzzLevel] = 0x40,
        [BuzzUnits] = 0x19,
    };

    private readonly BenchLedger _ledger;
    private readonly Dictionary<uint, uint> _registers = [];

    private uint _register;
    private bool _wasLetGo;
    private bool _isHeldAwake;
    private bool _sleeps;
    private int _missing;
    private uint _command;
    private int _looks;
    private uint _events;

    public VibratorChipModel(BenchLedger ledger)
    {
        _ledger = ledger;
        PutBack(s_settings);
        PutBack(s_memory);
    }

    /// <summary>What the chip says it is, a chip that is not on the bus, and one whose program never runs.</summary>
    public uint Kind { get; set; } = 0x40A260;
    public uint Revision { get; set; } = 0xB1;
    public bool Absent { get; set; }
    public bool ProgramNeverRuns { get; set; }

    /// <summary>Whether the pin that lets the chip run is high, and whether it has its voltage. Null for always.</summary>
    public Func<bool>? IsLetGo { get; set; }
    public Func<bool>? HasVoltage { get; set; }

    /// <summary>How many calls a chip that sleeps misses, and how many times its mailbox is read before it takes a command.</summary>
    public int CallsMissedAsleep { get; set; } = 1;
    public int LooksACommand { get; set; } = 1;

    /// <summary>A mailbox that takes nothing, and settings that keep what they hold.</summary>
    public bool TakesNoCommand { get; set; }
    public HashSet<uint> Stubborn { get; } = [];

    /// <summary>What it vibrated, a frequency, a strength and a length each, or a stop, and how many times it was restarted and slept.</summary>
    public List<string> Played { get; } = [];
    public int Restarts { get; private set; }
    public int Sleeps { get; private set; }

    public bool IsAsleep => _sleeps;

    public uint this[uint register] => _registers[register];

    /// <summary>Has the chip stop by itself, for a fault of <paramref name="events"/>.</summary>
    public void Fault(uint events)
    {
        _events |= events;
    }

    /// <summary>Looks at the chip's pin and at its voltage: it restarts once it has both again. To be called when either may have changed.</summary>
    public void Look()
    {
        bool runs = (IsLetGo is null || IsLetGo()) && (HasVoltage is null || HasVoltage());
        if (runs && !_wasLetGo)
        {
            Restart();
        }

        _wasLetGo = runs;
    }

    /// <inheritdoc/>
    public bool Answers(byte address)
    {
        Look();
        if (address != Address || Absent || !_wasLetGo)
        {
            return false;
        }

        if (_sleeps && _missing > 0)
        {
            _missing--;
            return false;
        }

        _sleeps = false;
        return true;
    }

    /// <inheritdoc/>
    public void Write(byte address, ReadOnlySpan<byte> data)
    {
        if (data.Length < 4 || data.Length % 4 != 0)
        {
            _ledger.Violation($"vibrator: a write of {data.Length} bytes");
            return;
        }

        _register = BinaryPrimitives.ReadUInt32BigEndian(data);
        for (int at = 4; at < data.Length; at += 4)
        {
            Take(_register + (uint)at - 4, BinaryPrimitives.ReadUInt32BigEndian(data[at..]));
        }

        SleepIfItMay();
    }

    /// <inheritdoc/>
    public void Read(byte address, Span<byte> data)
    {
        for (int at = 0; at + 4 <= data.Length; at += 4)
        {
            BinaryPrimitives.WriteUInt32BigEndian(data[at..], Give(_register + (uint)at));
        }
    }

    private void Take(uint register, uint value)
    {
        if (register == Mailbox)
        {
            Command(value);
        }
        else if (register == Events)
        {
            _events &= ~value;
        }
        else if (!_registers.ContainsKey(register))
        {
            _ledger.Violation($"vibrator: write of 0x{value:X} to 0x{register:X}, which the bench has no model of");
        }
        else if (!Stubborn.Contains(register))
        {
            _registers[register] = value;
        }
    }

    private uint Give(uint register)
    {
        switch (register)
        {
            case Device:
                return Kind;
            case RevisionRegister:
                return Revision;
            case Events:
                return _events;
            case ProgramState:
                return ProgramNeverRuns ? 1u : 2u;
            case Mailbox:
                if (!TakesNoCommand && _command != 0 && ++_looks > LooksACommand)
                {
                    _command = 0;
                }

                return _command;
            default:
                if (_registers.TryGetValue(register, out uint value))
                {
                    return value;
                }

                _ledger.Violation($"vibrator: read of 0x{register:X}, which the bench has no model of");
                return 0;
        }
    }

    private void Command(uint command)
    {
        if (_command != 0 && !TakesNoCommand && _looks <= LooksACommand && command != StayAwake)
        {
            _ledger.Violation($"vibrator: command 0x{command:X} over 0x{_command:X}, which was not taken");
        }

        _command = command;
        _looks = 0;
        switch (command)
        {
            case StayAwake:
                _isHeldAwake = true;
                break;
            case MaySleep:
                _isHeldAwake = false;
                break;
            case StopVibrating:
                Played.Add("stop");
                break;
            case Buzz:
                Vibrate();
                break;
            default:
                _ledger.Violation($"vibrator: command 0x{command:X}");
                break;
        }
    }

    private void Vibrate()
    {
        if (_registers[BoostCurrent] != 11 || _registers[BoostVoltage] != 150 || (_registers[BoostControl] & 4) == 0)
        {
            _ledger.Violation($"vibrator: vibrates with limits of {_registers[BoostVoltage]:X} {_registers[BoostControl]:X} {_registers[BoostCurrent]:X}");
        }

        if ((_registers[ClockInput] & (1u << 11)) == 0 || _registers[ClockDetection] != 0)
        {
            _ledger.Violation("vibrator: vibrates while its clock follows another");
        }

        if (!_isHeldAwake)
        {
            _ledger.Violation("vibrator: vibrates while it may sleep");
        }

        // What it was told while it had a fault it did not do.
        if (_events == 0)
        {
            Played.Add($"{_registers[BuzzFrequency]} Hz {_registers[BuzzLevel]:X} {_registers[BuzzUnits] * 4} ms");
        }
    }

    /// <summary>The model sleeps at once, where the chip waits a little.</summary>
    private void SleepIfItMay()
    {
        if (_isHeldAwake || _command != MaySleep)
        {
            return;
        }

        _command = 0;
        _sleeps = true;
        _missing = CallsMissedAsleep;
        Sleeps++;
        PutBack(s_settings);
    }

    private void Restart()
    {
        Restarts++;
        _sleeps = false;
        _isHeldAwake = false;
        _command = 0;
        _events = 1;
        PutBack(s_settings);
        PutBack(s_memory);
    }

    private void PutBack(Dictionary<uint, uint> values)
    {
        foreach ((uint register, uint value) in values)
        {
            _registers[register] = value;
        }
    }
}
