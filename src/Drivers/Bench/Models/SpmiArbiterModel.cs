using System.Collections.Generic;
using GlieseOS.Drivers.Qualcomm;
using GlieseOS.Drivers.Spmi;

namespace GlieseOS.Drivers.Bench.Models;

/// <summary>
/// A model of the arbiter of the SW5100's SPMI bus, of its fifth version, with the power chip
/// behind it. Its registers are the four blocks of the bus's node. It holds a driver to little:
/// the core and the configuration take no write, the channels that observe take one command
/// only, the one that reads, in the processor's own part of them, and those that write take one
/// byte, on a channel of the processor's own.
/// <para>
/// Each peripheral has three channels, each another processor's, and the second is the one of
/// the processor the driver runs on: a driver that takes the first or the last is seen.
/// </para>
/// </summary>
internal sealed class SpmiArbiterModel : IRegisterProvider
{
    // The core's registers, and the configuration's table.
    private const uint VersionRegister = 0x0000;
    private const uint FeaturesRegister = 0x0004;
    private const uint ChannelTable = 0x0900;
    private const uint OwnerTable = 0x0700;
    private const uint TableChannels = 512;

    /// <summary>What the features and the lines of the tables hold besides what a driver looks for in them.</summary>
    private const uint OtherFeatures = 0x00010000;
    private const uint OtherChannelBits = 0x01000055;
    private const uint OtherOwnerBits = 0x00000300;

    // A processor's part of the channels, a channel, and its registers.
    private const uint EnvironmentBytes = 0x10000;
    private const uint ChannelBytes = 0x80;
    private const uint WriterBytes = 0x10000;
    private const uint CommandRegister = 0x00;
    private const uint StatusRegister = 0x08;
    private const uint WrittenRegister = 0x10;
    private const uint FirstDataRegister = 0x18;
    private const uint SecondDataRegister = 0x1C;

    // The status: done, and how it did not go well.
    private const uint Done = 1u << 0;
    private const uint Failed = 1u << 1;
    private const uint Denied = 1u << 2;
    private const uint Dropped = 1u << 3;

    /// <summary>The command that reads at an address of sixteen bits, and what a register that was not read holds.</summary>
    private const uint ReadLong = 1;
    private const byte Stale = 0xEE;

    /// <summary>The peripherals of the chip's second half, which is device 1.</summary>
    private const ushort SecondHalf = 0x100;

    /// <summary>The table's first lines are nothing's, and the bus has a second device the driver was not told of.</summary>
    private const int EmptyLines = 5;
    private const ushort OtherDevice = 0x14F;

    private readonly BenchLedger _ledger;
    private readonly PowerChipModel _chip;
    private readonly PowerLinesModel? _lines;
    private readonly uint _environment;

    /// <summary>The peripheral each channel is for, 0 for a channel that is nothing's, and its owner.</summary>
    private readonly List<ushort> _peripherals = [];
    private readonly List<uint> _owners = [];

    private uint _asked = uint.MaxValue;
    private uint _told = uint.MaxValue;
    private uint _toldAnswer;
    private uint _toldValue;
    private uint _toldValueAt = uint.MaxValue;
    private uint _answer;
    private ulong _data;
    private int _looks;

    /// <param name="environment">The number the arbiter knows the processor by.</param>
    /// <param name="lines">The chip's second half, null for a bench that leaves it out.</param>
    public SpmiArbiterModel(BenchLedger ledger, PowerChipModel chip, uint environment, PowerLinesModel? lines = null)
    {
        _lines = lines;
        _ledger = ledger;
        _chip = chip;
        _environment = environment;
        for (int i = 0; i < EmptyLines; i++)
        {
            Add(0, 0);
        }

        foreach (uint owner in (uint[])[environment + 1, environment, environment + 2])
        {
            foreach (byte peripheral in PowerChipModel.Peripherals)
            {
                Add(peripheral, owner);
            }

            foreach (byte peripheral in lines is null ? [] : PowerLinesModel.Peripherals)
            {
                Add((ushort)(SecondHalf | peripheral), owner);
            }

            Add(OtherDevice, owner);
        }
    }

    /// <summary>What the arbiter says it is, and how many channels it says it has.</summary>
    public uint Version { get; set; } = 0x50010000;
    public uint ChannelCount { get; set; }

    /// <summary>The looks at its status a command takes, and an arbiter that never finishes one.</summary>
    public int LooksACommand { get; set; } = 3;
    public bool NeverDone { get; set; }

    /// <summary>The commands the arbiter was given, and how many times any of its registers was read or written.</summary>
    public List<uint> Commands { get; } = [];

    /// <summary>What was written, an address and a value each.</summary>
    public List<string> Written { get; } = [];
    public int Accesses { get; private set; }

    /// <summary>Makes a channel another peripheral's, 0 for nothing's.</summary>
    public void SetPeripheral(int channel, ushort peripheral)
    {
        _peripherals[channel] = peripheral;
    }

    /// <inheritdoc/>
    public IRegisters Open(int resourceIndex)
    {
        return new Block(this, resourceIndex);
    }

    private void Add(ushort peripheral, uint owner)
    {
        _peripherals.Add(peripheral);
        _owners.Add(owner);
        ChannelCount++;
    }

    private uint Read(int block, uint offset)
    {
        Accesses++;
        switch (block)
        {
            case SpmiArbiter.CoreResource when offset == VersionRegister:
                return Version;
            case SpmiArbiter.CoreResource when offset == FeaturesRegister:
                return OtherFeatures | ChannelCount;
            case SpmiArbiter.CoreResource when TryLine(offset, ChannelTable, out int channel):
                return channel >= _peripherals.Count || _peripherals[channel] == 0 ? 0 : OtherChannelBits | ((uint)_peripherals[channel] << 8);
            case SpmiArbiter.ConfigurationResource when TryLine(offset, OwnerTable, out int channel):
                return OtherOwnerBits | (channel < _owners.Count ? _owners[channel] : 0);
            case SpmiArbiter.ChannelsResource when offset == _asked + StatusRegister:
                return NeverDone || _looks++ < LooksACommand ? 0 : _answer;
            case SpmiArbiter.WritersResource when offset == _told + StatusRegister:
                return NeverDone || _looks++ < LooksACommand ? 0 : _toldAnswer;
            case SpmiArbiter.ChannelsResource when offset == _asked + FirstDataRegister:
                return (uint)_data;
            case SpmiArbiter.ChannelsResource when offset == _asked + SecondDataRegister:
                return (uint)(_data >> 32);
            default:
                _ledger.Violation($"arbiter: read of 0x{offset:X} in block {block}, which the bench has no model of");
                return 0;
        }
    }

    private void Write(int block, uint offset, uint value)
    {
        Accesses++;
        if (block == SpmiArbiter.WritersResource)
        {
            WriteRegister(offset / WriterBytes, offset % WriterBytes, value);
            return;
        }

        uint channel = offset % EnvironmentBytes / ChannelBytes;
        if (block != SpmiArbiter.ChannelsResource || offset / EnvironmentBytes != _environment || offset % ChannelBytes != CommandRegister
            || channel >= _peripherals.Count || _peripherals[(int)channel] == 0)
        {
            _ledger.Violation($"arbiter: write of 0x{value:X} to 0x{offset:X} in block {block}");
            return;
        }

        Commands.Add(value);
        uint bytes = (value & 0x7) + 1;
        uint register = (value >> 4) & 0xFF;
        if (value >> 27 != ReadLong || (value & 0x07FFF008) != 0 || register + bytes > ISpmiBus.PeripheralBytes)
        {
            _ledger.Violation($"arbiter: command 0x{value:X}, which does not read registers of one peripheral");
            return;
        }

        if (_owners[(int)channel] != _environment)
        {
            _ledger.Violation($"arbiter: channel {channel} is another processor's, and this one has its own");
        }

        _asked = offset - CommandRegister;
        _looks = 0;
        uint peripheral = _peripherals[(int)channel];
        ushort address = (ushort)((peripheral << 8) | register);
        PowerLinesModel? lines = peripheral is >= SecondHalf and not OtherDevice ? _lines : null;
        SpmiStatus status = lines is not null ? lines.Refusals.GetValueOrDefault(address, SpmiStatus.Done)
            : peripheral >= SecondHalf ? SpmiStatus.Failed
            : _chip.Refusals.GetValueOrDefault(address, SpmiStatus.Done);
        _answer = AnswerOf(status);
        _data = 0;
        for (int i = 0; i < ISpmiBus.MostBytes; i++)
        {
            ushort at = (ushort)(address + i);
            ulong read = status == SpmiStatus.Done && i < bytes ? lines?.Read(at) ?? _chip.Read(at) : Stale;
            _data |= read << (8 * i);
        }
    }

    private void WriteRegister(uint channel, uint register, uint value)
    {
        ushort peripheral = channel < _peripherals.Count ? _peripherals[(int)channel] : (ushort)0;
        if (peripheral == 0 || _owners[(int)channel] != _environment)
        {
            _ledger.Violation($"arbiter: write on channel {channel}, which is not this processor's");
            return;
        }

        if (register == WrittenRegister)
        {
            _toldValue = value;
            _toldValueAt = channel;
            return;
        }

        if (register != CommandRegister || _toldValueAt != channel || (value & ~0xFF0u) != 0)
        {
            _ledger.Violation($"arbiter: write of 0x{value:X} to 0x{register:X} of channel {channel}, which writes no byte");
            return;
        }

        _told = channel * WriterBytes;
        _toldValueAt = uint.MaxValue;
        _looks = 0;
        ushort address = (ushort)(((uint)peripheral << 8) | (value >> 4));
        SpmiStatus status = peripheral >= SecondHalf ? SpmiStatus.Failed : _chip.WriteRefusals.GetValueOrDefault(address, SpmiStatus.Done);
        _toldAnswer = AnswerOf(status);
        if (status == SpmiStatus.Done)
        {
            Written.Add($"{address:X4} {_toldValue:X2}");
            _chip.Write(address, (byte)_toldValue);
        }
    }

    private static uint AnswerOf(SpmiStatus status)
    {
        return status switch
        {
            SpmiStatus.Denied => Done | Denied,
            SpmiStatus.Failed => Done | Failed,
            SpmiStatus.Dropped => Done | Dropped,
            _ => Done,
        };
    }

    /// <summary>The line of a table a register is, when it is one.</summary>
    private static bool TryLine(uint offset, uint table, out int line)
    {
        line = (int)(offset - table) / 4;
        return offset >= table && offset < table + (TableChannels * 4) && offset % 4 == 0;
    }

    /// <summary>One of the arbiter's blocks of registers.</summary>
    private sealed class Block : IRegisters
    {
        private readonly SpmiArbiterModel _arbiter;
        private readonly int _index;

        public Block(SpmiArbiterModel arbiter, int index)
        {
            _arbiter = arbiter;
            _index = index;
        }

        /// <inheritdoc/>
        public uint Read32(uint offset)
        {
            return _arbiter.Read(_index, offset);
        }

        /// <inheritdoc/>
        public void Write32(uint offset, uint value)
        {
            _arbiter.Write(_index, offset, value);
        }
    }
}
