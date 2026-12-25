using System;

namespace GlieseOS.Drivers.Bench;

/// <summary>
/// A model of the watch's WiFi chip as an SDIO card with no firmware in it: off until its
/// power pin is driven high, then found, selected and read as the SDIO specification has it,
/// with Broadcom's function 1 over it, a window on the chip's own bus, where the first
/// register says what the chip is.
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
    private const uint TuplesPointer = 0x09;
    private const uint FunctionOneBlockLength = 0x110;
    private const uint LastCommonRegister = 0x1FF;
    private const byte ResetCard = 0x08;
    private const byte FunctionOne = 0x02;

    /// <summary>Where the model keeps its tuples.</summary>
    private const uint TuplesAt = 0x1000;

    private const uint WindowLow = 0x1000A;
    private const uint WindowMiddle = 0x1000B;
    private const uint WindowHigh = 0x1000C;
    private const uint ClockRegister = 0x1000E;
    private const uint PullUpRegister = 0x1000F;
    private const byte ForceSlowClock = 0x01;
    private const byte ForceFastClock = 0x02;
    private const byte AskSlowClock = 0x08;
    private const byte AskFastClock = 0x10;
    private const byte SlowClockThere = 0x40;
    private const byte FastClockThere = 0x80;
    private const byte ClockRequests = 0x3F;
    private const uint WholeRegister = 0x8000;
    private const uint InWindow = 0x7FFF;
    private const uint FirstRegister = 0x18000000;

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

    /// <param name="pins">The pin controller, for the level of the chip's power pin.</param>
    /// <param name="powerPin">The pin that turns the chip on when it is driven high.</param>
    /// <param name="now">The time in microseconds, for a chip that takes some to start; null for one that starts at once.</param>
    public WifiChipModel(BenchLedger ledger, PinControllerModel pins, uint powerPin, Func<ulong>? now = null)
    {
        _ledger = ledger;
        _pins = pins;
        _powerPin = powerPin;
        _now = now;
        _on = pins.DrivesHigh(powerPin);
        pins.Changed += PinChanged;
    }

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
    public uint Identity { get; set; } = 0x1A224381;

    /// <summary>How long the chip takes to answer once it is turned on, when the model was given the time.</summary>
    public ulong StartMicroseconds { get; set; } = 150000;

    /// <summary>How many times the clock register is read before the clock asked for is there.</summary>
    public int ClockReadsBeforeThere { get; set; } = 3;

    /// <summary>How many times function 1 reads not ready before it is.</summary>
    public int ReadyReadsBeforeReady { get; set; } = 2;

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

    /// <summary>The length of function 1's blocks, as a driver set it.</summary>
    public uint BlockLength => _blockLength;

    /// <summary>Answers a command on a bus that reaches the chip.</summary>
    /// <param name="hertz">The frequency of the bus's clock.</param>
    /// <returns>Null when the chip does not answer.</returns>
    public SdioModelAnswer? Command(byte command, uint argument, uint hertz)
    {
        if (Absent || !_on || _dead)
        {
            return null;
        }

        if (_now is not null && _now() - _onSince < StartMicroseconds)
        {
            return null;
        }

        // A card is found at 400 kHz at most, and this model is never taken past it.
        if (hertz > SlowestBusHertz)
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

    private SdioModelAnswer? Extended(uint argument)
    {
        uint function = (argument >> FunctionShift) & FunctionBits;
        uint address = (argument >> AddressShift) & AddressBits;
        uint count = argument & CountBits;
        if ((argument & WriteBit) != 0 || (argument & BlockMode) != 0)
        {
            _ledger.Violation($"wifi chip: extended command 0x{argument:X}, a write or blocks, which the bench has no model of");
            return null;
        }

        if (function != 1 || (_enabled & FunctionOne) == 0 || RefusesFunctionOne)
        {
            return new SdioModelAnswer(InTransferState | BadFunction);
        }

        // The chip's own bus answers only while its clock runs.
        bool clocked = (_clock & (ForceSlowClock | ForceFastClock)) != 0;
        if (!clocked)
        {
            _ledger.Violation("wifi chip: a register of the chip read with its clock off");
            return new SdioModelAnswer(InTransferState);
        }

        if ((address & WholeRegister) == 0 || count != 4)
        {
            _ledger.Violation($"wifi chip: read of {count} bytes at 0x{address:X}, which is not a whole register");
            return new SdioModelAnswer(InTransferState);
        }

        uint register = _window | (address & InWindow);
        uint value = 0;
        if (register == FirstRegister)
        {
            value = Identity;
        }
        else
        {
            _ledger.Violation($"wifi chip: read of the chip's register 0x{register:X}, which the bench has no model of");
        }

        byte[] bytes = [(byte)value, (byte)(value >> 8), (byte)(value >> 16), (byte)(value >> 24)];
        return new SdioModelAnswer(InTransferState, data: bytes);
    }

    private uint ReadCommon(uint address)
    {
        if (address >= TuplesAt)
        {
            return Tuple(address - TuplesAt);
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
                if ((_enabled & FunctionOne) == 0 || FunctionOneNeverReady)
                {
                    return 0;
                }

                return _readyReads++ >= ReadyReadsBeforeReady ? FunctionOne : (uint)0;
            case InterruptEnable:
                return _interrupts;
            case BusInterface:
                return _busInterface;
            case FunctionOneBlockLength:
                return _blockLength & 0xFF;
            case FunctionOneBlockLength + 1:
                return _blockLength >> 8;
            case TuplesPointer:
                return NoTuples ? 0 : TuplesAt & 0xFF;
            case TuplesPointer + 1:
                return NoTuples ? 0 : (TuplesAt >> 8) & 0xFF;
            case TuplesPointer + 2:
                return NoTuples ? 0 : (TuplesAt >> 16) & 0xFF;
            default:
                return 0;
        }
    }

    private uint WriteCommon(uint address, byte data)
    {
        switch (address)
        {
            case FunctionEnable:
                _enabled = data;
                _readyReads = 0;
                break;
            case InterruptEnable:
                _interrupts = data;
                break;
            case Abort:
                if ((data & ResetCard) != 0)
                {
                    Reset();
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
        if ((_clock & (AskFastClock | ForceFastClock)) != 0)
        {
            value |= FastClockThere;
        }

        return value;
    }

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

                _clock = (byte)(data & ClockRequests);
                if ((data & (AskSlowClock | AskFastClock)) != 0)
                {
                    _clockReads = 0;
                }

                break;
            case PullUpRegister:
                PullUpsWritten = true;
                break;
            default:
                _ledger.Violation($"wifi chip: write of 0x{data:X} to function 1 at 0x{address:X}, which the bench has no model of");
                break;
        }

        return data;
    }
}
