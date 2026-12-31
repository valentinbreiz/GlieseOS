using System;
using System.Collections.Generic;

namespace GlieseOS.Drivers.Bench.Models;

/// <summary>
/// A model of the watch's WiFi chip as an SDIO card: off until its power pin is driven high,
/// then found, selected, and read and written as the SDIO specification has it, a byte, some
/// bytes or blocks at a time. Over it, Broadcom's two functions: function 1, a window on the
/// chip's own bus (<see cref="WifiChipBusModel"/>), and function 2, which the frames to and
/// from a running firmware go through (<see cref="WifiFirmwareModel"/>).
/// <para>
/// It answers as the documents the drivers were written from say a card does.
/// <see cref="WifiWatchState"/> sets it to what a watch's chip answered.
/// </para>
/// </summary>
internal sealed class WifiChipModel
{
    private const uint Ready = 1u << 31;
    private const uint VoltageBits = 0x00FFFFFF;
    private const uint SlowestBusHertz = 400000;

    private const uint WriteBit = 1u << 31;
    private const int FunctionShift = 28;
    private const uint FunctionBits = 0x7;
    private const uint BlockMode = 1u << 27;
    private const uint AddressGoesUp = 1u << 26;
    private const int MostBytes = 512;
    private const int AddressShift = 9;
    private const uint AddressBits = 0x1FFFF;
    private const uint CountBits = 0x1FF;

    /// <summary>The flags of an answer to a read or a write: the state the card is in, and what it refuses.</summary>
    private const uint InCommandState = 0x1000;
    private const uint InTransferState = 0x2000;
    private const uint BadFunction = 0x0200;

    private const uint RevisionRegister = 0x00;
    private const uint FunctionEnable = 0x02;
    private const uint FunctionReady = 0x03;
    private const uint InterruptEnable = 0x04;
    private const uint Abort = 0x06;
    private const uint BusInterface = 0x07;
    private const uint CapabilitiesRegister = 0x08;
    private const uint TuplesPointer = 0x09;
    private const uint CardAbilities = 0xF0;
    private const uint FunctionOneTuples = 0x109;
    private const uint FunctionOneBlockLength = 0x110;
    private const uint FunctionTwoTuples = 0x209;
    private const uint FunctionTwoBlockLength = 0x210;
    private const uint LastCommonRegister = 0x2FF;
    private const byte ResetCard = 0x08;
    private const byte FunctionOne = 0x02;
    private const byte FunctionTwo = 0x04;
    private const byte ManyBlocks = 0x02;

    /// <summary>Where the model keeps its tuples: the card's, then each function's.</summary>
    private const uint TuplesAt = 0x1000;
    private const uint FunctionTuplesAt = 0x1000;

    private const uint WindowLow = 0x1000A;
    private const uint WindowMiddle = 0x1000B;
    private const uint WindowHigh = 0x1000C;
    private const uint Watermark = 0x10008;
    private const uint DeviceControl = 0x10009;
    private const uint FrameControl = 0x1000D;
    private const uint ClockRegister = 0x1000E;
    private const uint PullUpRegister = 0x1000F;
    private const uint WriteLeftLow = 0x10019;
    private const uint WriteLeftHigh = 0x1001A;
    private const uint ReadLeftLow = 0x1001B;
    private const uint ReadLeftHigh = 0x1001C;
    private const uint BusyControl = 0x1001D;
    private const uint WakeControl = 0x1001E;
    private const uint SleepControl = 0x1001F;
    private const byte EndRead = 0x01;
    private const byte EndWrite = 0x02;
    private const byte ForceSlowClock = 0x01;
    private const byte ForceFastClock = 0x02;
    private const byte AskSlowClock = 0x08;
    private const byte AskFastClock = 0x10;
    private const byte SlowClockThere = 0x40;
    private const byte FastClockThere = 0x80;
    private const byte ClockRequests = 0x3F;
    private const uint WholeRegister = 0x8000;
    private const uint InWindow = 0x7FFF;
    private const uint WindowLength = 0x8000;

    private readonly BenchLedger _ledger;
    private readonly PinControllerModel _pins;
    private readonly uint _powerPin;
    private readonly Func<ulong>? _now;

    private bool _on;
    private ulong _onSince;
    private bool _dead;
    private int _asked;
    private bool _ready;
    private bool _selected;
    private byte _enabled;
    private int _readyReads;
    private byte _interrupts;
    private byte _busInterface;
    private uint _window;
    private byte _clock;
    private int _clockReads;
    private uint _blockLength;
    private uint _blockLength2;
    private byte _watermark;
    private byte _deviceControl;
    private byte _busyControl;
    private byte _wakeControl;
    private byte _sleepControl;
    private byte _cardAbilities;
    private bool _functionTwoReady;

    /// <param name="pins">The pin controller, for the level of the chip's power pin.</param>
    /// <param name="powerPin">The pin that turns the chip on when it is driven high.</param>
    /// <param name="now">The time in microseconds, for a chip that takes some to start; null for one that starts at once.</param>
    public WifiChipModel(BenchLedger ledger, PinControllerModel pins, uint powerPin, Func<ulong>? now = null)
    {
        _ledger = ledger;
        _pins = pins;
        _powerPin = powerPin;
        _now = now;
        Bus = new WifiChipBusModel(ledger);
        _on = pins.DrivesHigh(powerPin);
        pins.Changed += PinChanged;
    }

    /// <summary>What is on the chip's own bus, behind function 1.</summary>
    public WifiChipBusModel Bus { get; }

    /// <summary>The firmware the chip runs once it was given one.</summary>
    public WifiFirmwareModel Firmware => Bus.Firmware;

    /// <summary>What the card answers when asked what it is: two functions, and the voltages from 2.0 to 3.6 V.</summary>
    public uint Conditions { get; set; } = 0x20FFFF00;

    /// <summary>How many times the card says it is not ready before it is.</summary>
    public int NotReadyAnswers { get; set; } = 2;

    /// <summary>The address the card gives itself.</summary>
    public uint RelativeAddress { get; set; } = 1;

    /// <summary>The card's revision, and who its tuples say made it.</summary>
    public byte Revision { get; set; } = 0x43;

    public ushort Vendor { get; set; } = 0x02D0;

    public ushort Device { get; set; } = 0x4381;

    /// <summary>A card with no tuples at all, and one whose tuples start with its maker's.</summary>
    public bool NoTuples { get; set; }

    public bool MakerTupleFirst { get; set; }

    /// <summary>The chip's first register: a 4381, revision 2, package 2.</summary>
    public uint Identity
    {
        get => Bus.Identity;
        set => Bus.Identity = value;
    }

    /// <summary>What the card says it can do: several blocks in a command, among it.</summary>
    public byte CardCapabilities { get; set; } = 0x03;

    /// <summary>The fastest clock the card answers at once it was found.</summary>
    public uint FastestHertz { get; set; } = 25000000;

    /// <summary>The longest block each function's tuples give it, and a card whose functions have no tuples.</summary>
    public ushort FunctionOneLongestBlock { get; set; } = 64;

    public ushort FunctionTwoLongestBlock { get; set; } = 512;

    public bool NoFunctionTuples { get; set; }

    /// <summary>The device control as the chip's power leaves it: bit 3 cuts the card's lines off from the chip.</summary>
    public byte DeviceControlAtStart { get; set; }

    /// <summary>How long the chip takes to answer once it is turned on, when the model was given the time.</summary>
    public ulong StartMicroseconds { get; set; } = 150000;

    /// <summary>How many times the clock register is read before the clock asked for is there.</summary>
    public int ClockReadsBeforeThere { get; set; } = 3;

    /// <summary>How many times function 1 reads not ready before it is.</summary>
    public int ReadyReadsBeforeReady { get; set; } = 2;

    /// <summary>Whether the chip's bus has its voltage, on a bench that has the power chip's lines; always when it is null.</summary>
    public Func<bool>? BusHasVoltage { get; set; }

    /// <summary>A chip that is not there, one whose function 1 never comes up, one whose clock never starts, and a clock register that keeps another value than the one written.</summary>
    public bool Absent { get; set; }

    public bool FunctionOneNeverReady { get; set; }

    public bool ClockNeverStarts { get; set; }

    public byte? ClockRegisterReads { get; set; }

    /// <summary>A card that refuses every read and write of function 1.</summary>
    public bool RefusesFunctionOne { get; set; }

    /// <summary>How many times the chip was turned on, and its registers as a driver left them.</summary>
    public int TimesTurnedOn { get; private set; }

    public bool IsSelected => _selected;

    public byte ClockValue => _clock;

    /// <summary>The window on the chip's bus, to leave it where a firmware or an earlier start could.</summary>
    public uint Window
    {
        get => _window;
        set => _window = value;
    }

    /// <summary>The functions that are turned on, a bit each.</summary>
    public byte EnabledFunctions => _enabled;

    public bool PullUpsWritten { get; private set; }

    /// <summary>The length of function 1's blocks, as a driver set it, and of function 2's.</summary>
    public uint BlockLength => _blockLength;

    public uint FrameBlockLength => _blockLength2;

    /// <summary>Function 1's other registers as a driver left them, and what the card was told it may do.</summary>
    public byte WatermarkValue => _watermark;

    public byte DeviceControlValue => _deviceControl;

    public byte BusyControlValue => _busyControl;

    public byte WakeControlValue => _wakeControl;

    public byte SleepControlValue => _sleepControl;

    public byte CardAbilitiesValue => _cardAbilities;

    /// <summary>Which of the next commands the card does not answer, counted from 1; 0 for none.</summary>
    public int CommandToLose { get; set; }

    /// <summary>The functions the card was told to stop a command of, in the order it was told.</summary>
    public List<byte> Aborts { get; } = [];

    /// <summary>How many commands moved blocks, and how many bytes went through function 2 each way.</summary>
    public int BlockCommands { get; private set; }

    public long FrameBytesRead { get; private set; }

    public long FrameBytesWritten { get; private set; }

    /// <summary>Answers a command on a bus that reaches the chip.</summary>
    /// <param name="hertz">The frequency of the bus's clock.</param>
    /// <returns>Null when the chip does not answer.</returns>
    public SdioModelAnswer? Command(byte command, uint argument, uint hertz)
    {
        if (Absent || !_on || _dead || BusHasVoltage?.Invoke() == false)
        {
            return null;
        }

        if (_now is not null && _now() - _onSince < StartMicroseconds)
        {
            return null;
        }

        if (CommandToLose > 0 && --CommandToLose == 0)
        {
            return null;
        }

        // A card is found at 400 kHz at most, and answers a faster clock once it was.
        if (hertz > (_selected ? FastestHertz : SlowestBusHertz))
        {
            return null;
        }

        switch (command)
        {
            case 0:
                return null;
            case 5:
                return OperatingConditions(argument);
            case 3:
                return _ready ? new SdioModelAnswer(RelativeAddress << 16) : null;
            case 7:
                _selected = _ready && (argument >> 16) == RelativeAddress;
                return _selected ? new SdioModelAnswer(0x1E00) : null;
            case 52:
                return _selected ? Direct(argument) : null;
            case 53:
                return _selected ? Extended(argument) : null;
            default:
                _ledger.Violation($"wifi chip: command {command}, which the bench has no model of");
                return null;
        }
    }

    private void PinChanged(uint pin)
    {
        if (pin != _powerPin)
        {
            return;
        }

        bool on = _pins.DrivesHigh(_powerPin);
        if (on == _on)
        {
            return;
        }

        _on = on;
        Reset();
        if (on)
        {
            TimesTurnedOn++;
            _onSince = _now is null ? 0 : _now();
        }
    }

    private void Reset()
    {
        _dead = false;
        _asked = 0;
        _ready = false;
        _selected = false;
        _enabled = 0;
        _readyReads = 0;
        _interrupts = 0;
        _busInterface = 0;
        _window = 0;
        _clock = 0;
        _clockReads = 0;
        _blockLength = 0;
        _blockLength2 = 0;
        _watermark = 0;
        _deviceControl = DeviceControlAtStart;
        _busyControl = 0;
        _wakeControl = 0;
        _sleepControl = 0;
        _cardAbilities = 0;
        _functionTwoReady = false;
        Bus.PowerOn();
    }

    private SdioModelAnswer? OperatingConditions(uint argument)
    {
        if (argument == 0)
        {
            return new SdioModelAnswer(Conditions | (_ready ? Ready : 0), isChecked: false);
        }

        // A card told no voltage it offers stops answering until it is turned off.
        if ((argument & Conditions & VoltageBits) == 0)
        {
            _dead = true;
            return null;
        }

        _ready = _asked++ >= NotReadyAnswers;
        return new SdioModelAnswer(Conditions | (_ready ? Ready : 0), isChecked: false);
    }

    private SdioModelAnswer Direct(uint argument)
    {
        bool write = (argument & WriteBit) != 0;
        uint function = (argument >> FunctionShift) & FunctionBits;
        uint address = (argument >> AddressShift) & AddressBits;
        byte data = (byte)argument;

        if (function == 0)
        {
            return new SdioModelAnswer(InCommandState | (write ? WriteCommon(address, data) : ReadCommon(address)));
        }

        if (function != 1 || (_enabled & FunctionOne) == 0 || RefusesFunctionOne)
        {
            return new SdioModelAnswer(InCommandState | BadFunction);
        }

        return new SdioModelAnswer(InCommandState | (write ? WriteFunctionOne(address, data) : ReadFunctionOne(address)));
    }

    /// <summary>The data a write command was answered it could send. Call it once the data is there.</summary>
    /// <param name="argument">The argument of the command.</param>
    public void Written(uint argument, byte[] data)
    {
        uint function = (argument >> FunctionShift) & FunctionBits;
        uint address = (argument >> AddressShift) & AddressBits;
        if (function == 1)
        {
            Bus.Write(_window | (address & InWindow), data, (address & WholeRegister) != 0);
            return;
        }

        FrameBytesWritten += data.Length;
        Firmware.Write(data);
    }

    private SdioModelAnswer? Extended(uint argument)
    {
        bool write = (argument & WriteBit) != 0;
        bool blocks = (argument & BlockMode) != 0;
        uint function = (argument >> FunctionShift) & FunctionBits;
        uint address = (argument >> AddressShift) & AddressBits;
        int count = (int)(argument & CountBits);

        bool one = function == 1 && (_enabled & FunctionOne) != 0 && !RefusesFunctionOne;
        bool two = function == 2 && (_enabled & FunctionTwo) != 0 && _functionTwoReady;
        if (!one && !two)
        {
            return new SdioModelAnswer(InTransferState | BadFunction);
        }

        int blockLength = (int)(one ? _blockLength : _blockLength2);
        int longest = one ? FunctionOneLongestBlock : FunctionTwoLongestBlock;
        int length;
        if (blocks)
        {
            BlockCommands++;
            if ((CardCapabilities & ManyBlocks) == 0 || blockLength == 0 || count == 0)
            {
                _ledger.Violation($"wifi chip: {count} blocks of {blockLength} bytes asked of function {function}, which the card does not move");
                return null;
            }

            length = count * blockLength;
        }
        else
        {
            length = count == 0 ? MostBytes : count;
            blockLength = length;
            if (length > longest)
            {
                _ledger.Violation($"wifi chip: {length} bytes without blocks, more than function {function} takes ({longest})");
                return null;
            }
        }

        if (two)
        {
            // Frames are read at one address, as from a queue.
            if (!write && (argument & AddressGoesUp) != 0)
            {
                _ledger.Violation("wifi chip: a frame read with the address going up");
            }

            if (write)
            {
                return new SdioModelAnswer(InTransferState, takes: length, blockLength: blockLength);
            }

            FrameBytesRead += length;
            return new SdioModelAnswer(InTransferState, data: Firmware.Read(length), blockLength: blockLength);
        }

        // The chip's own bus answers only while its clock runs.
        if (!ClockThere)
        {
            _ledger.Violation($"wifi chip: the chip's bus reached at 0x{_window | (address & InWindow):X} with its clock off (0x{_clock:X}, {_clockReads} reads)");
            return write ? new SdioModelAnswer(InTransferState, takes: length, blockLength: blockLength) : new SdioModelAnswer(InTransferState, data: new byte[length], blockLength: blockLength);
        }

        uint offset = address & InWindow;
        if (address > (WholeRegister | InWindow) || (argument & AddressGoesUp) == 0 || offset + (uint)length > WindowLength)
        {
            _ledger.Violation($"wifi chip: {length} bytes at 0x{address:X} of function 1, which is not within its window");
            return null;
        }

        if (write)
        {
            return new SdioModelAnswer(InTransferState, takes: length, blockLength: blockLength);
        }

        byte[] bytes = new byte[length];
        Bus.Read(_window | offset, bytes, (address & WholeRegister) != 0);
        return new SdioModelAnswer(InTransferState, data: bytes, blockLength: blockLength);
    }

    private uint ReadCommon(uint address)
    {
        if (address >= TuplesAt)
        {
            uint which = (address - TuplesAt) / FunctionTuplesAt;
            uint at = (address - TuplesAt) % FunctionTuplesAt;
            return which == 0 ? Tuple(at) : FunctionTuple(which, at);
        }

        if (address > LastCommonRegister)
        {
            _ledger.Violation($"wifi chip: read of function 0 at 0x{address:X}, which the bench has no model of");
            return 0;
        }

        switch (address)
        {
            case RevisionRegister:
                return Revision;
            case FunctionEnable:
                return _enabled;
            case FunctionReady:
                _functionTwoReady = Firmware.FunctionTwoReady((_enabled & FunctionTwo) != 0);
                uint two = _functionTwoReady ? FunctionTwo : (uint)0;
                if ((_enabled & FunctionOne) == 0 || FunctionOneNeverReady)
                {
                    return two;
                }

                return (_readyReads++ >= ReadyReadsBeforeReady ? FunctionOne : (uint)0) | two;
            case InterruptEnable:
                return _interrupts;
            case BusInterface:
                return _busInterface;
            case FunctionOneBlockLength:
                return _blockLength & 0xFF;
            case FunctionOneBlockLength + 1:
                return _blockLength >> 8;
            case FunctionTwoBlockLength:
                return _blockLength2 & 0xFF;
            case FunctionTwoBlockLength + 1:
                return _blockLength2 >> 8;
            case CapabilitiesRegister:
                return CardCapabilities;
            case CardAbilities:
                return _cardAbilities;
            case TuplesPointer:
                return NoTuples ? 0 : TuplesAt & 0xFF;
            case TuplesPointer + 1:
                return NoTuples ? 0 : (TuplesAt >> 8) & 0xFF;
            case TuplesPointer + 2:
                return NoTuples ? 0 : (TuplesAt >> 16) & 0xFF;
            case FunctionOneTuples:
            case FunctionTwoTuples:
                return 0;
            case FunctionOneTuples + 1:
                return NoFunctionTuples ? 0 : (TuplesAt + FunctionTuplesAt) >> 8;
            case FunctionTwoTuples + 1:
                return NoFunctionTuples ? 0 : (TuplesAt + (2 * FunctionTuplesAt)) >> 8;
            case FunctionOneTuples + 2:
            case FunctionTwoTuples + 2:
                return 0;
            default:
                return 0;
        }
    }

    private uint WriteCommon(uint address, byte data)
    {
        switch (address)
        {
            case FunctionEnable:
                // A function comes up some reads after it is turned on, not after another is.
                if ((data & ~_enabled & FunctionOne) != 0)
                {
                    _readyReads = 0;
                }

                _enabled = data;
                break;
            case InterruptEnable:
                _interrupts = data;
                break;
            case Abort:
                if ((data & ResetCard) != 0)
                {
                    Reset();
                }
                else
                {
                    // The command a function was in is stopped: bits 2:0 name the function.
                    Aborts.Add((byte)(data & 0x7));
                }

                break;
            case BusInterface:
                _busInterface = data;
                break;
            case FunctionOneBlockLength:
                _blockLength = (_blockLength & 0xFF00) | data;
                break;
            case FunctionOneBlockLength + 1:
                _blockLength = (_blockLength & 0x00FF) | ((uint)data << 8);
                break;
            case FunctionTwoBlockLength:
                _blockLength2 = (_blockLength2 & 0xFF00) | data;
                break;
            case FunctionTwoBlockLength + 1:
                _blockLength2 = (_blockLength2 & 0x00FF) | ((uint)data << 8);
                break;
            case CardAbilities:
                _cardAbilities = data;
                break;
            default:
                _ledger.Violation($"wifi chip: write of 0x{data:X} to function 0 at 0x{address:X}, which the bench has no model of");
                break;
        }

        return data;
    }

    /// <summary>The card's tuples: what it is for, who made it, and the end.</summary>
    private uint Tuple(uint at)
    {
        byte[] maker = [0x20, 0x04, (byte)Vendor, (byte)(Vendor >> 8), (byte)Device, (byte)(Device >> 8)];
        byte[] purpose = [0x21, 0x02, 0x0C, 0x00];
        byte[] tuples = MakerTupleFirst ? [.. maker, .. purpose, 0xFF] : [.. purpose, 0x00, .. maker, 0xFF];
        if (at >= (uint)tuples.Length)
        {
            _ledger.Violation($"wifi chip: tuples read past their end, at {at}");
            return 0xFF;
        }

        return tuples[at];
    }

    /// <summary>A function's tuples: the one that describes it, its longest block at bytes 12 and 13, and the end.</summary>
    private uint FunctionTuple(uint function, uint at)
    {
        ushort longest = function == 1 ? FunctionOneLongestBlock : FunctionTwoLongestBlock;
        byte[] tuples = new byte[45];
        tuples[0] = 0x22;
        tuples[1] = 42;
        tuples[2] = 0x01;
        tuples[2 + 12] = (byte)longest;
        tuples[2 + 13] = (byte)(longest >> 8);
        tuples[44] = 0xFF;
        if (at >= (uint)tuples.Length)
        {
            _ledger.Violation($"wifi chip: function {function}'s tuples read past their end, at {at}");
            return 0xFF;
        }

        return tuples[at];
    }

    private uint ReadFunctionOne(uint address)
    {
        switch (address)
        {
            case WindowLow:
                return (_window >> 8) & 0x80;
            case WindowMiddle:
                return (_window >> 16) & 0xFF;
            case WindowHigh:
                return _window >> 24;
            case ClockRegister:
                return ClockRegisterReads ?? ClockRead();
            case PullUpRegister:
                return 0;
            case Watermark:
                return _watermark;
            case DeviceControl:
                return _deviceControl;
            case BusyControl:
                return _busyControl;
            case WakeControl:
                return _wakeControl;
            case SleepControl:
                return _sleepControl;
            case WriteLeftLow:
            case WriteLeftHigh:
                return 0;
            case ReadLeftLow:
                return (uint)Firmware.LeftOfFrame & 0xFF;
            case ReadLeftHigh:
                return (uint)Firmware.LeftOfFrame >> 8;
            default:
                _ledger.Violation($"wifi chip: read of function 1 at 0x{address:X}, which the bench has no model of");
                return 0;
        }
    }

    /// <summary>Whether the clock that was asked for is there: some reads after it was asked.</summary>
    private bool ClockThere => !ClockNeverStarts && _clockReads > ClockReadsBeforeThere
        && (_clock & (AskSlowClock | ForceSlowClock | AskFastClock | ForceFastClock)) != 0;

    private uint ClockRead()
    {
        _clockReads++;
        uint value = _clock;
        if (!ClockThere)
        {
            return value;
        }

        value |= SlowClockThere;
        if (FastClockIsThere)
        {
            value |= FastClockThere;
        }

        return value;
    }

    /// <summary>Only a firmware that runs brings the fast clock.</summary>
    private bool FastClockIsThere => ClockThere && (_clock & (AskFastClock | ForceFastClock)) != 0 && Firmware.Runs;

    private uint WriteFunctionOne(uint address, byte data)
    {
        switch (address)
        {
            case WindowLow:
                _window = (_window & 0xFFFF0000) | ((uint)(data & 0x80) << 8);
                break;
            case WindowMiddle:
                _window = (_window & 0xFF00FFFF) | ((uint)data << 16);
                break;
            case WindowHigh:
                _window = (_window & 0x00FFFFFF) | ((uint)data << 24);
                break;
            case ClockRegister:
                // Forcing a clock that is not there yet is not what the chip is to be asked.
                if ((data & ForceSlowClock) != 0 && !ClockThere)
                {
                    _ledger.Violation("wifi chip: the clock forced before the chip said it was there");
                }

                if ((data & ForceFastClock) != 0 && !(ClockThere && Firmware.Runs))
                {
                    _ledger.Violation("wifi chip: the fast clock forced before the chip said it was there");
                }

                // A clock comes some reads after it is first asked for; asked for again while
                // it runs, it stays.
                bool hadAny = (_clock & (AskSlowClock | ForceSlowClock | AskFastClock | ForceFastClock)) != 0;
                bool hadFast = (_clock & (AskFastClock | ForceFastClock)) != 0;
                _clock = (byte)(data & ClockRequests);
                bool asksAny = (data & (AskSlowClock | AskFastClock)) != 0;
                bool asksFast = (data & AskFastClock) != 0;
                if ((asksAny && !hadAny) || (asksFast && !hadFast))
                {
                    _clockReads = 0;
                }

                break;
            case PullUpRegister:
                PullUpsWritten = true;
                break;
            case Watermark:
                _watermark = data;
                break;
            case DeviceControl:
                _deviceControl = data;
                break;
            case BusyControl:
                _busyControl = data;
                break;
            case WakeControl:
                _wakeControl = data;
                break;
            case SleepControl:
                _sleepControl = data;
                break;
            case FrameControl:
                if ((data & EndRead) != 0)
                {
                    Firmware.EndRead();
                }

                if ((data & EndWrite) != 0)
                {
                    Firmware.EndWrite();
                }

                break;
            default:
                _ledger.Violation($"wifi chip: write of 0x{data:X} to function 1 at 0x{address:X}, which the bench has no model of");
                break;
        }

        return data;
    }
}
