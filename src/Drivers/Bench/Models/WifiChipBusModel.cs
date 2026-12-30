using System;
using System.Collections.Generic;

namespace GlieseOS.Drivers.Bench.Models;

/// <summary>
/// A model of what is on the WiFi chip's own bus, behind function 1 of its card: the table
/// of its blocks, their registers and wrappers, the memory of its processor, and the word at
/// address 0 the processor starts from. The processor itself is not modelled: when it is
/// let go, the model looks at what its memory holds and says whether a firmware would run
/// (<see cref="WifiFirmwareModel"/>).
/// <para>
/// The table follows the format the drivers read; which blocks the watch's chip has, and
/// where, is not known before a watch says it: the addresses here are the ones the watch's
/// own kernel names for its power block and two wrappers, and guesses for the rest.
/// </para>
/// </summary>
internal sealed class WifiChipBusModel
{
    public const uint CommonRegisters = 0x18000000;
    public const uint RadioRegisters = 0x18001000;
    public const uint SdioRegisters = 0x18002000;
    public const uint IndexRegisters = 0x18010000;
    public const uint PowerRegisters = 0x18012000;
    public const uint ProcessorRegisters = 0x18030000;
    public const uint CommonWrapper = 0x18100000;
    public const uint RadioWrapper = 0x18101000;
    public const uint SdioWrapper = 0x18102000;
    public const uint ProcessorWrapper = 0x18130000;
    public const uint ProcessorSlaveWrapper = 0x18131000;
    public const uint TableAt = 0x1810E000;

    /// <summary>Where the processor's memory starts, and how much its four banks make: two of 1 MiB, one of 384 KiB and one of 128 KiB.</summary>
    public const uint MemoryStart = 0x740000;
    public const uint MemoryLength = 0x280000;

    /// <summary>What the model's firmware leaves in memory: its shared words, its console and the console's text, under the settings.</summary>
    public const uint SharedOffset = MemoryLength - 0x10000;
    public const uint ConsoleOffset = SharedOffset + 0x40;
    public const uint TextOffset = SharedOffset + 0x100;
    public const uint TextLength = 0x400;

    private const uint Broadcom = 0x4BF;
    private const uint Arm = 0x43B;

    private const uint IdentityRegister = 0x00;
    private const uint AbilitiesRegister = 0x04;
    private const uint MoreAbilitiesRegister = 0xAC;
    private const uint TablePointer = 0xFC;
    private const uint HasPowerBlock = 1u << 28;
    private const uint PowerBlockApart = 1u << 6;

    private const uint ResourceState = 0x60C;
    private const uint LeastResources = 0x618;
    private const uint MostResources = 0x61C;
    private const uint Retention = 0x670;

    private const uint IndexRegister = 0x40;

    private const uint BankCounts = 0x04;
    private const uint BankIndex = 0x40;
    private const uint BankInfo = 0x44;

    private const uint WrapperControl = 0x408;
    private const uint WrapperResetControl = 0x800;
    private const uint WrapperResetStatus = 0x804;
    private const uint ClockOn = 0x1;
    private const uint ClockForced = 0x2;
    private const uint Halted = 0x20;
    private const uint InReset = 0x1;

    private const uint BusControl = 0x000;
    private const uint Signals = 0x020;
    private const uint SignalMask = 0x024;
    private const uint MailboxToChip = 0x040;
    private const uint MailboxDataToChip = 0x048;
    private const uint MailboxDataFromChip = 0x04C;

    private readonly BenchLedger _ledger;
    private readonly uint[] _table;
    private readonly Dictionary<uint, uint> _wrapperControl = [];
    private readonly Dictionary<uint, uint> _wrapperReset = [];

    private byte[]? _memory;
    private uint _startWord;
    private uint _bankIndex;
    private uint _signals;

    public WifiChipBusModel(BenchLedger ledger)
    {
        _ledger = ledger;
        _table = BuildTable();
        Firmware = new WifiFirmwareModel(ledger, this);
        PowerOn();
    }

    /// <summary>The firmware that runs, or not, once the processor is let go.</summary>
    public WifiFirmwareModel Firmware { get; }

    /// <summary>The chip's first register: a 4381, revision 2, package 2.</summary>
    public uint Identity { get; set; } = 0x1A224381;

    /// <summary>The revisions the table gives the chip's SDIO block and its common registers.</summary>
    public uint SdioRevision { get; set; } = 31;

    public uint CommonRevision { get; set; } = 68;

    /// <summary>A table with no processor in it, and one that never ends.</summary>
    public bool NoProcessor { get; set; }

    public bool TableNeverEnds { get; set; }

    /// <summary>A processor whose wrapper reads as if nothing were there, and one that says it has no memory.</summary>
    public bool NoProcessorWrapper { get; set; }

    public bool NoMemory { get; set; }

    /// <summary>A memory that keeps nothing of what is written to it, and one where address 0 keeps another word than the one written.</summary>
    public bool MemoryKeepsNothing { get; set; }

    public bool StartWordSticks { get; set; }

    /// <summary>What the power block says the chip keeps through its sleep once the firmware runs: 0 for a chip that sleeps and wakes by itself.</summary>
    public uint RetentionValue { get; set; }

    /// <summary>The power block's registers as a driver left them, and the index register.</summary>
    public uint MostResourcesValue { get; private set; } = 0x0F000000;

    public uint LeastResourcesValue { get; private set; } = 0x03000000;

    public uint IndexValue { get; private set; }

    /// <summary>The SDIO block's registers as a driver left them.</summary>
    public uint BusControlValue { get; private set; }

    public uint SignalMaskValue { get; private set; }

    public uint MailboxDataToChipValue { get; private set; }

    /// <summary>The word the firmware left for the host, and what the block signals.</summary>
    public uint MailboxDataFromChipValue { get; set; }

    public uint SignalsValue => _signals;

    /// <summary>The control register of the processor's wrapper, as a driver left it.</summary>
    public uint ProcessorControl => _wrapperControl[ProcessorWrapper];

    /// <summary>A processor whose wrapper keeps its clock bit while it is held in reset, as a chip may be found.</summary>
    public bool ProcessorClockBitAtStart { get; set; }

    /// <summary>The word at address 0, which the processor starts from.</summary>
    public uint StartWord => _startWord;

    /// <summary>How many times the processor was halted and let go, and how many bytes of memory were written.</summary>
    public int TimesHalted { get; private set; }

    public int TimesLetGo { get; private set; }

    public long MemoryBytesWritten { get; private set; }

    /// <summary>Whether the processor is held: in reset, or out of it with its halt bit.</summary>
    public bool ProcessorHeld
    {
        get
        {
            uint control = _wrapperControl[ProcessorWrapper];
            return (_wrapperReset[ProcessorWrapper] & InReset) != 0 || (control & Halted) != 0 || (control & ClockOn) == 0;
        }
    }

    /// <summary>Whether the processor is in reset, or without a clock: its registers and its memory, which is its own, are then out of reach.</summary>
    public bool ProcessorInReset => (_wrapperReset[ProcessorWrapper] & InReset) != 0 || (_wrapperControl[ProcessorWrapper] & ClockOn) == 0;

    /// <summary>The chip as its power leaves it: every block's registers at their start, the processor in reset, the memory empty.</summary>
    public void PowerOn()
    {
        _wrapperControl[CommonWrapper] = ClockOn;
        _wrapperControl[RadioWrapper] = 0;
        _wrapperControl[SdioWrapper] = ClockOn;
        _wrapperControl[ProcessorWrapper] = ProcessorClockBitAtStart ? ClockOn : 0;
        _wrapperControl[ProcessorSlaveWrapper] = 0;
        _wrapperReset[CommonWrapper] = 0;
        _wrapperReset[RadioWrapper] = InReset;
        _wrapperReset[SdioWrapper] = 0;
        _wrapperReset[ProcessorWrapper] = InReset;
        _wrapperReset[ProcessorSlaveWrapper] = InReset;
        _memory = null;
        _startWord = 0;
        _bankIndex = 0;
        _signals = 0;
        MostResourcesValue = 0x0F000000;
        LeastResourcesValue = 0x03000000;
        IndexValue = 0;
        BusControlValue = 0;
        SignalMaskValue = 0;
        MailboxDataToChipValue = 0;
        MailboxDataFromChipValue = 0;
        Firmware.Stop();
    }

    /// <summary>Raises signals of the SDIO block, as the firmware does.</summary>
    public void Signal(uint bits)
    {
        _signals |= bits;
    }

    /// <summary>A copy of some bytes of the processor's memory, by their offset in it.</summary>
    public byte[] Memory(uint offset, int length)
    {
        byte[] bytes = new byte[length];
        if (_memory is not null)
        {
            Array.Copy(_memory, offset, bytes, 0, length);
        }

        return bytes;
    }

    /// <summary>The bytes of the processor's memory itself, for the firmware to read its settings and leave its words.</summary>
    public byte[] MemoryBytes => _memory ??= new byte[MemoryLength];

    /// <summary>Reads bytes of the chip's bus: a register, or memory.</summary>
    /// <param name="wholeWords">Whether the access was asked for as 32-bit ones.</param>
    public void Read(uint address, byte[] into, bool wholeWords)
    {
        if (IsMemory(address, into.Length))
        {
            if (ProcessorInReset)
            {
                _ledger.Violation($"wifi chip: memory read at 0x{address:X} while its processor is in reset");
                return;
            }

            if (_memory is not null && !MemoryKeepsNothing)
            {
                Array.Copy(_memory, address - MemoryStart, into, 0, into.Length);
            }

            return;
        }

        if (address == 0 && into.Length == 4)
        {
            if (ProcessorInReset)
            {
                _ledger.Violation("wifi chip: the word the processor starts from read while it is in reset");
            }

            Store(into, 0, _startWord);
            return;
        }

        if (!wholeWords || into.Length % 4 != 0 || (address & 3) != 0)
        {
            _ledger.Violation($"wifi chip: read of {into.Length} bytes at 0x{address:X} of its bus, which is not whole registers");
            return;
        }

        for (int i = 0; i < into.Length; i += 4)
        {
            Store(into, i, ReadRegister(address + (uint)i));
        }
    }

    /// <summary>Writes bytes of the chip's bus: a register, or memory.</summary>
    public void Write(uint address, byte[] data, bool wholeWords)
    {
        if (IsMemory(address, data.Length))
        {
            // The memory is the processor's own: it is written with the processor out of
            // reset and halted, as the watch's own kernel has it.
            if (ProcessorInReset)
            {
                _ledger.Violation($"wifi chip: memory written at 0x{address:X} while its processor is in reset");
                return;
            }

            if (!ProcessorHeld)
            {
                _ledger.Violation($"wifi chip: memory written at 0x{address:X} while its processor runs");
            }

            MemoryBytesWritten += data.Length;
            if (!MemoryKeepsNothing)
            {
                Array.Copy(data, 0, MemoryBytes, address - MemoryStart, data.Length);
            }

            return;
        }

        if (address == 0 && data.Length == 4)
        {
            if (ProcessorInReset)
            {
                _ledger.Violation("wifi chip: the word the processor starts from written while it is in reset");
            }
            else if (!ProcessorHeld)
            {
                _ledger.Violation("wifi chip: the word the processor starts from written while it runs");
            }

            _startWord = StartWordSticks ? 0xDEADBEEF : Load(data, 0);
            return;
        }

        if (!wholeWords && data.Length == 2 && address == IndexRegisters + IndexRegister)
        {
            IndexValue = (uint)(data[0] | (data[1] << 8));
            return;
        }

        if (!wholeWords || data.Length != 4 || (address & 3) != 0)
        {
            _ledger.Violation($"wifi chip: write of {data.Length} bytes at 0x{address:X} of its bus, which is not a whole register");
            return;
        }

        WriteRegister(address, Load(data, 0));
    }

    private static bool IsMemory(uint address, int length)
    {
        return address >= MemoryStart && address + (uint)length <= MemoryStart + MemoryLength && address + (uint)length >= address;
    }

    private uint ReadRegister(uint address)
    {
        if (address >= TableAt && address < TableAt + 0x1000)
        {
            uint index = (address - TableAt) / 4;
            if (index < (uint)_table.Length)
            {
                return TableEntry(index);
            }

            // Past its end a table reads its last entry on, or empty ones when it has no end.
            return TableNeverEnds ? 0u : 0xFu;
        }

        uint block = address & 0xFFFFF000;
        uint offset = address & 0xFFF;
        switch (block)
        {
            case CommonRegisters:
                switch (offset)
                {
                    case IdentityRegister:
                        return Identity;
                    case AbilitiesRegister:
                        return HasPowerBlock;
                    case MoreAbilitiesRegister:
                        return PowerBlockApart;
                    case TablePointer:
                        return TableAt;
                    case Retention:
                        // A chip whose power block has no registers of its own has them here,
                        // and another has nothing here.
                        if (CommonRevision >= 35)
                        {
                            break;
                        }

                        return Firmware.Runs ? RetentionValue : 0x0C000000;
                }

                break;
            case PowerRegisters:
                switch (offset)
                {
                    case ResourceState:
                        return MostResourcesValue;
                    case LeastResources:
                        return LeastResourcesValue;
                    case MostResources:
                        return MostResourcesValue;
                    case Retention:
                        return Firmware.Runs ? RetentionValue : 0x0C000000;
                }

                break;
            case IndexRegisters:
                if (offset == IndexRegister)
                {
                    return IndexValue;
                }

                break;
            case ProcessorRegisters:
                if ((_wrapperReset[ProcessorWrapper] & InReset) != 0 || (_wrapperControl[ProcessorWrapper] & ClockOn) == 0)
                {
                    _ledger.Violation($"wifi chip: register 0x{offset:X} of the processor read while it is in reset");
                    return 0;
                }

                switch (offset)
                {
                    case BankCounts:
                        // Two banks of one kind and two of the other.
                        return NoMemory ? 0 : 0x22u;
                    case BankIndex:
                        return _bankIndex;
                    case BankInfo:
                        // Two banks of 128 units of 8 KiB, one of 48, and one of 128 units of 1 KiB.
                        return _bankIndex switch
                        {
                            0 or 1 => 0x7Fu,
                            2 => 0x2Fu,
                            3 => 0x27Fu,
                            _ => 0u,
                        };
                }

                break;
            case SdioRegisters:
                switch (offset)
                {
                    case BusControl:
                        return BusControlValue;
                    case Signals:
                        Firmware.SignalsRead();
                        return _signals;
                    case SignalMask:
                        return SignalMaskValue;
                    case MailboxDataFromChip:
                        return MailboxDataFromChipValue;
                }

                break;
            case CommonWrapper:
            case RadioWrapper:
            case SdioWrapper:
            case ProcessorWrapper:
            case ProcessorSlaveWrapper:
                if (NoProcessorWrapper && block == ProcessorWrapper)
                {
                    return 0xFFFFFFFF;
                }

                switch (offset)
                {
                    case WrapperControl:
                        return _wrapperControl[block];
                    case WrapperResetControl:
                        return _wrapperReset[block];
                    case WrapperResetStatus:
                        return 0;
                }

                break;
        }

        _ledger.Violation($"wifi chip: read of the chip's register 0x{address:X}, which the bench has no model of");
        return 0;
    }

    private void WriteRegister(uint address, uint value)
    {
        uint block = address & 0xFFFFF000;
        uint offset = address & 0xFFF;
        switch (block)
        {
            case PowerRegisters:
                if (offset == MostResources)
                {
                    MostResourcesValue = value;
                    return;
                }

                if (offset == LeastResources)
                {
                    // What the chip keeps on must be among what it may turn on.
                    if ((value & ~MostResourcesValue) != 0)
                    {
                        _ledger.Violation($"wifi chip: resources 0x{value:X} kept on that it may not turn on (0x{MostResourcesValue:X})");
                    }

                    LeastResourcesValue = value;
                    return;
                }

                break;
            case ProcessorRegisters:
                if (offset == BankIndex)
                {
                    _bankIndex = value;
                    return;
                }

                break;
            case SdioRegisters:
                switch (offset)
                {
                    case BusControl:
                        BusControlValue = value;
                        return;
                    case Signals:
                        _signals &= ~value;
                        return;
                    case SignalMask:
                        SignalMaskValue = value;
                        return;
                    case MailboxToChip:
                        Firmware.HostSignalled(value);
                        return;
                    case MailboxDataToChip:
                        MailboxDataToChipValue = value;
                        return;
                }

                break;
            case CommonWrapper:
            case RadioWrapper:
            case SdioWrapper:
            case ProcessorWrapper:
            case ProcessorSlaveWrapper:
                if (NoProcessorWrapper && block == ProcessorWrapper)
                {
                    return;
                }

                if (offset == WrapperControl)
                {
                    WriteWrapper(block, value, _wrapperReset[block]);
                    return;
                }

                if (offset == WrapperResetControl)
                {
                    WriteWrapper(block, _wrapperControl[block], value);
                    return;
                }

                break;
        }

        _ledger.Violation($"wifi chip: write of 0x{value:X} to the chip's register 0x{address:X}, which the bench has no model of");
    }

    private void WriteWrapper(uint wrapper, uint control, uint reset)
    {
        bool wasHeld = ProcessorHeld;
        _wrapperControl[wrapper] = control;
        _wrapperReset[wrapper] = reset & InReset;
        if (wrapper != ProcessorWrapper)
        {
            return;
        }

        // A block is let out of reset with its clock forced through its gates.
        if ((reset & InReset) == 0 && (control & ClockOn) == 0)
        {
            _ledger.Violation("wifi chip: the processor let out of reset without a clock");
        }

        bool held = ProcessorHeld;
        if (held && !wasHeld)
        {
            TimesHalted++;
            Firmware.Stop();
        }
        else if (!held && wasHeld)
        {
            TimesLetGo++;
            Firmware.ProcessorLetGo();
        }
    }

    private uint TableEntry(uint index)
    {
        uint entry = _table[index];

        // The revisions are the model's settings, read when the table is.
        if (index == _sdioSecond)
        {
            entry = (entry & 0x00FFFFFF) | (SdioRevision << 24);
        }
        else if (index == _commonSecond)
        {
            entry = (entry & 0x00FFFFFF) | (CommonRevision << 24);
        }
        else if (NoProcessor && index == _processorFirst)
        {
            entry = Block(Broadcom, 0x135);
        }
        else if (TableNeverEnds && index == (uint)_table.Length - 1)
        {
            entry = 0;
        }

        return entry;
    }

    private uint _sdioSecond;
    private uint _commonSecond;
    private uint _processorFirst;

    /// <summary>
    /// The table: the common registers, the radio, the SDIO block, the index and power
    /// blocks, which have no wrapper, a block that answers at nothing, a bridge, ARM's
    /// default block with its wrapper, and the processor, which has a master wrapper before
    /// its slave one, two ports and an address whose size follows it.
    /// </summary>
    private uint[] BuildTable()
    {
        List<uint> t = [];

        t.Add(Block(Broadcom, 0x800));
        _commonSecond = (uint)t.Count;
        t.Add(Counts(0, slaveWrappers: 1, masterWrappers: 0, slavePorts: 1, masterPorts: 0));
        t.Add(Address(CommonRegisters, 0, 0x00));
        t.Add(Address(CommonWrapper, 0, 0x80));

        // An entry that means nothing, between two blocks.
        t.Add(0);

        t.Add(Block(Broadcom, 0x812));
        t.Add(Counts(0x60, slaveWrappers: 1, masterWrappers: 0, slavePorts: 1, masterPorts: 1));
        t.Add(MasterPort(0, 1));
        t.Add(Address(RadioRegisters, 0, 0x00));
        t.Add(Address(RadioWrapper, 0, 0x80));

        t.Add(Block(Broadcom, 0x829));
        _sdioSecond = (uint)t.Count;
        t.Add(Counts(0, slaveWrappers: 1, masterWrappers: 0, slavePorts: 1, masterPorts: 0));
        t.Add(Address(SdioRegisters, 0, 0x00));
        t.Add(Address(SdioWrapper, 0, 0x80));

        t.Add(Block(Broadcom, 0x840));
        t.Add(Counts(0x12, slaveWrappers: 0, masterWrappers: 0, slavePorts: 1, masterPorts: 0));
        t.Add(Address(IndexRegisters, 0, 0x00));

        t.Add(Block(Broadcom, 0x827));
        t.Add(Counts(0x26, slaveWrappers: 0, masterWrappers: 0, slavePorts: 1, masterPorts: 0));
        t.Add(Address(PowerRegisters, 0, 0x00));

        // A block with no port and no wrapper, and one without wrapper that is not among the kept ones.
        t.Add(Block(Broadcom, 0x135));
        t.Add(Counts(1, slaveWrappers: 0, masterWrappers: 0, slavePorts: 0, masterPorts: 0));
        t.Add(Block(Broadcom, 0x136));
        t.Add(Counts(1, slaveWrappers: 0, masterWrappers: 0, slavePorts: 1, masterPorts: 0));
        t.Add(Address(0x18020000, 0, 0x00));

        // A bridge: its two addresses are bridged ones, and it has a wrapper.
        t.Add(Block(Arm, 0x135));
        t.Add(Counts(0, slaveWrappers: 1, masterWrappers: 0, slavePorts: 1, masterPorts: 0));
        t.Add(Address(0x18200000, 0, 0x40) | 0x30);
        t.Add(0x00100000);
        t.Add(Address(0x18400000, 0, 0x40) | 0x30);
        t.Add(0x00100000);
        t.Add(Address(0x18104000, 0, 0x80));

        // ARM's default block, which answers wherever nothing else does, and has a wrapper.
        t.Add(Block(Arm, 0xFFF));
        t.Add(Counts(0, slaveWrappers: 1, masterWrappers: 0, slavePorts: 1, masterPorts: 0));
        t.Add(Address(0x18300000, 0, 0x00) | 0x30);
        t.Add(0x00100000);
        t.Add(Address(0x18105000, 0, 0x80));

        _processorFirst = (uint)t.Count;
        t.Add(Block(Broadcom, 0x83E));
        t.Add(Counts(0x0D, slaveWrappers: 1, masterWrappers: 1, slavePorts: 2, masterPorts: 1));
        t.Add(MasterPort(1, 2));
        t.Add(Address(ProcessorRegisters, 0, 0x00));
        t.Add(Address(0x00000000, 1, 0x00) | 0x30);
        t.Add(0x00800000);
        t.Add(Address(ProcessorWrapper, 0, 0xC0));
        t.Add(Address(ProcessorSlaveWrapper, 1, 0x80));

        t.Add(0xF);
        return [.. t];
    }

    private static uint Block(uint maker, uint number)
    {
        return (maker << 20) | (number << 8) | 0x1;
    }

    private static uint Counts(uint revision, uint slaveWrappers, uint masterWrappers, uint slavePorts, uint masterPorts)
    {
        return (revision << 24) | (slaveWrappers << 19) | (masterWrappers << 14) | (slavePorts << 9) | (masterPorts << 4) | 0x1;
    }

    private static uint MasterPort(uint port, uint user)
    {
        return (user << 8) | (port << 4) | 0x3;
    }

    private static uint Address(uint address, uint port, uint what)
    {
        return address | (port << 8) | what | 0x5;
    }

    private static void Store(byte[] bytes, int at, uint value)
    {
        bytes[at] = (byte)value;
        bytes[at + 1] = (byte)(value >> 8);
        bytes[at + 2] = (byte)(value >> 16);
        bytes[at + 3] = (byte)(value >> 24);
    }

    private static uint Load(byte[] bytes, int at)
    {
        return bytes[at] | ((uint)bytes[at + 1] << 8) | ((uint)bytes[at + 2] << 16) | ((uint)bytes[at + 3] << 24);
    }
}
