using System.Collections.Generic;

namespace GlieseOS.Drivers.Bench;

/// <summary>
/// A model of an SD controller of the SW5100, as far as an SDIO card is found and read with
/// it: the standard registers a command goes through, and Qualcomm's handshake on power. It
/// answers a register only while its bus clock runs, and a command reaches the card only
/// once the bus has power and a clock and its pins are the controller's.
/// </summary>
internal sealed class SdControllerModel : IRegisters
{
    private const uint BlockRegister = 0x04;
    private const uint ArgumentRegister = 0x08;
    private const uint CommandRegister = 0x0C;
    private const uint AnswerRegister = 0x10;
    private const uint BufferRegister = 0x20;
    private const uint StateRegister = 0x24;
    private const uint ControlRegister = 0x28;
    private const uint ClockRegister = 0x2C;
    private const uint StatusRegister = 0x30;
    private const uint StatusEnableRegister = 0x34;
    private const uint SignalEnableRegister = 0x38;
    private const uint CapabilitiesRegister = 0x40;
    private const uint VersionRegister = 0xFC;
    private const uint VendorSettings = 0x20C;
    private const uint CapabilitiesOverride = 0x21C;
    private const uint PowerRequest = 0x240;
    private const uint PowerRequestMask = 0x244;
    private const uint PowerRequestClear = 0x248;
    private const uint PowerAnswer = 0x24C;
    private const uint VendorSettings3 = 0x250;
    private const uint CoreVersionRegister = 0x318;

    private const uint ReadsData = 1u << 4;
    private const uint AnswerLengthBits = 0x3;
    private const uint CheckCrc = 0x08;
    private const uint CheckNumber = 0x10;
    private const uint DataFollows = 0x20;

    private const uint CommandLineBusy = 1u << 0;
    private const uint DataLinesBusy = 1u << 1;
    private const uint BufferHasData = 1u << 11;
    private const uint LinesHigh = 0x01F00000;

    private const uint PowerOn = 1u << 8;
    private const int VoltageShift = 9;
    private const uint VoltageBits = 0x7;

    private const uint InternalClock = 1u << 0;
    private const uint InternalClockStable = 1u << 1;
    private const uint CardClock = 1u << 2;
    private const uint ClockAndWaitBits = 0x000FFFFD;
    private const uint ResetAll = 1u << 24;
    private const uint ResetCommandLine = 1u << 25;
    private const uint ResetDataLines = 1u << 26;
    private const uint ResetBits = ResetAll | ResetCommandLine | ResetDataLines;

    private const uint CommandDone = 1u << 0;
    private const uint TransferDone = 1u << 1;
    private const uint BufferReadable = 1u << 5;
    private const uint AnyError = 1u << 15;
    private const uint AnswerTimeout = 1u << 16;
    private const uint AnswerCrc = 1u << 17;
    private const uint AnswerNumber = 1u << 19;
    private const uint DataTimeout = 1u << 20;
    private const uint DataCrc = 1u << 21;
    private const uint ErrorBits = 0x007F0000;

    private const uint BusOffAsked = 1u << 0;
    private const uint BusOnAsked = 1u << 1;
    private const uint BusDone = 1u << 0;
    private const uint BusFailed = 1u << 1;
    private const uint PadVoltageSwitchable = 1u << 15;
    private const uint AlternateBuffer = 1u << 10;

    private readonly BenchLedger _ledger;
    private readonly SdccClockModel _clocks;
    private readonly PinControllerModel _pins;
    private readonly WifiChipModel? _card;
    private readonly uint _clockPin;
    private readonly uint _commandPin;
    private readonly uint[] _dataPins;
    private readonly uint _pinFunction;

    private uint _block;
    private uint _argument;
    private uint _command;
    private uint _answer;
    private uint _control;
    private uint _clock;
    private uint _stuckResets;
    private uint _status;
    private uint _statusEnable;
    private uint _signalEnable;
    private uint _powerRequest;
    private bool _powerWanted;
    private bool _busPowered;
    private bool _commandLineHeld;
    private bool _dataLinesHeld;
    private int _busyReads;
    private byte[]? _data;
    private int _dataAt;

    /// <param name="card">The chip on the bus, null for a bus with nothing on it.</param>
    /// <param name="dataPins">The pins of the bus's data lines, line 0 first.</param>
    /// <param name="pinFunction">The place of the controller among its pins' functions.</param>
    public SdControllerModel(BenchLedger ledger, SdccClockModel clocks, PinControllerModel pins, WifiChipModel? card, uint clockPin, uint commandPin, uint[] dataPins, uint pinFunction)
    {
        _ledger = ledger;
        _clocks = clocks;
        _pins = pins;
        _card = card;
        _clockPin = clockPin;
        _commandPin = commandPin;
        _dataPins = dataPins;
        _pinFunction = pinFunction;
    }

    /// <summary>What the controller says it can do: 1.8 V and no other voltage until told otherwise.</summary>
    public uint Capabilities { get; set; } = 0x0428C8B2;

    /// <summary>The versions the controller reads of itself.</summary>
    public uint Version { get; set; } = 0x7202;

    public uint CoreVersion { get; set; } = 0x10000080;

    /// <summary>Qualcomm's settings, as a firmware could leave them and as a driver did.</summary>
    public uint VendorValue { get; set; } = 0xA1C;

    public uint Vendor3Value { get; set; } = AlternateBuffer;

    /// <summary>A controller that asks for its bus's power to be cut when it is reset with the bus on, and holds the reset until answered.</summary>
    public bool ResetWaitsForAnswer { get; set; }

    /// <summary>Bits of the state register the model gives no meaning to, which a watch's controller reads set.</summary>
    public uint OtherStateBits { get; set; }

    /// <summary>How many times the command line reads busy after a command, before it is free for the next.</summary>
    public int BusyReadsAfterCommand { get; set; } = 2;

    /// <summary>A power request left from before the kernel started.</summary>
    public uint PowerRequestValue
    {
        get => _powerRequest;
        set => _powerRequest = value;
    }

    public uint PowerMaskValue { get; private set; }

    /// <summary>Sets the bus as a firmware that used it could leave it: powered at 3.0 V, its request long answered.</summary>
    public void LeavePowered()
    {
        _control = PowerOn | (6u << VoltageShift);
        _powerWanted = true;
        _busPowered = true;
    }

    /// <summary>The last answer a power request was given, and how many were given.</summary>
    public uint LastPowerAnswer { get; private set; }

    public int PowerAnswers { get; private set; }

    /// <summary>A reset that never ends, an internal clock that never settles, a bus whose power bit never takes.</summary>
    public bool ResetNeverEnds { get; set; }

    public bool PowerNeverTakes { get; set; }

    public bool InternalClockNeverSettles { get; set; }

    /// <summary>A controller that asks nothing when its bus is powered, and one whose requests only read once unmasked.</summary>
    public bool AsksNothing { get; set; }

    public bool RequestsNeedMask { get; set; }

    /// <summary>The registers read and written, the ones written, and the commands sent, each as its number and its argument.</summary>
    public int Accesses { get; private set; }

    public int Writes { get; private set; }

    public List<string> Commands { get; } = [];

    /// <summary>Whether a status of the controller was ever told to raise an interrupt.</summary>
    public bool RaisesInterrupts { get; private set; }

    public uint StatusEnableValue => _statusEnable;

    public uint ControlValue => _control;

    public uint ClockValue => _clock;

    public bool BusPowered => _busPowered;

    /// <summary>Whether the bus's pins are the controller's, the command and data lines pulled up.</summary>
    public bool PinsWired
    {
        get
        {
            bool wired = _pins.HasFunction(_clockPin, _pinFunction) && _pins.IsBusLine(_commandPin, _pinFunction);
            for (int i = 0; i < _dataPins.Length; i++)
            {
                wired &= _pins.IsBusLine(_dataPins[i], _pinFunction);
            }

            return wired;
        }
    }

    private bool CardClocked => (_clock & (InternalClock | CardClock)) == (InternalClock | CardClock)
        && !InternalClockNeverSettles && _clocks.CoreClockRuns;

    /// <inheritdoc/>
    public uint Read32(uint offset)
    {
        if (!Reachable(offset))
        {
            return 0;
        }

        switch (offset)
        {
            case BlockRegister:
                return _block;
            case ArgumentRegister:
                return _argument;
            case CommandRegister:
                return _command;
            case AnswerRegister:
                return _answer;
            case BufferRegister:
                return NextWord();
            case StateRegister:
                bool busy = _commandLineHeld || _busyReads > 0;
                if (_busyReads > 0)
                {
                    _busyReads--;
                }

                return (busy ? CommandLineBusy : 0)
                    | (_dataLinesHeld || _data is not null ? DataLinesBusy : 0)
                    | (_data is not null ? BufferHasData : 0)
                    | (PinsWired ? LinesHigh : 0)
                    | OtherStateBits;
            case ControlRegister:
                return _control;
            case ClockRegister:
                bool stable = (_clock & InternalClock) != 0 && !InternalClockNeverSettles && _clocks.CoreClockRuns;
                return _clock | (stable ? InternalClockStable : 0) | _stuckResets;
            case StatusRegister:
                return _status | ((_status & ErrorBits) != 0 ? AnyError : 0);
            case StatusEnableRegister:
                return _statusEnable;
            case SignalEnableRegister:
                return _signalEnable;
            case CapabilitiesRegister:
            case CapabilitiesOverride:
                return Capabilities;
            case VersionRegister:
                return Version << 16;
            case VendorSettings:
                return VendorValue;
            case VendorSettings3:
                return Vendor3Value;
            case PowerRequest:
                return RequestsNeedMask ? _powerRequest & PowerMaskValue : _powerRequest;
            case PowerRequestMask:
                return PowerMaskValue;
            case PowerAnswer:
                return LastPowerAnswer;
            case CoreVersionRegister:
                return CoreVersion;
            default:
                _ledger.Violation($"sd controller: read of 0x{offset:X}, which the bench has no model of");
                return 0;
        }
    }

    /// <inheritdoc/>
    public void Write32(uint offset, uint value)
    {
        if (!Reachable(offset))
        {
            return;
        }

        Writes++;
        switch (offset)
        {
            case BlockRegister:
                _block = value;
                break;
            case ArgumentRegister:
                _argument = value;
                break;
            case CommandRegister:
                _command = value;
                Send();
                break;
            case ControlRegister:
                WriteControl(value);
                break;
            case ClockRegister:
                WriteClock(value);
                break;
            case StatusRegister:
                _status &= ~value;
                break;
            case StatusEnableRegister:
                _statusEnable = value;
                break;
            case SignalEnableRegister:
                _signalEnable = value;
                RaisesInterrupts |= value != 0;
                break;
            case CapabilitiesOverride:
                Capabilities = value;
                break;
            case VendorSettings:
                VendorValue = value;
                break;
            case VendorSettings3:
                Vendor3Value = value;
                break;
            case PowerRequestMask:
                PowerMaskValue = value;
                break;
            case PowerRequestClear:
                _powerRequest &= ~value;
                break;
            case PowerAnswer:
                // An answer given before the request was cleared is one the controller did not ask for yet.
                if ((_powerRequest & (BusOnAsked | BusOffAsked)) != 0)
                {
                    _ledger.Violation("sd controller: a power request answered before it was cleared");
                }

                LastPowerAnswer = value;
                PowerAnswers++;
                _busPowered = _powerWanted && (value & BusDone) != 0 && (value & BusFailed) == 0;
                if (!ResetNeverEnds)
                {
                    _stuckResets = 0;
                }

                break;
            default:
                _ledger.Violation($"sd controller: write of 0x{value:X} to 0x{offset:X}, which the bench has no model of");
                break;
        }
    }

    private bool Reachable(uint offset)
    {
        Accesses++;
        if (_clocks.BusClockRuns)
        {
            return true;
        }

        _ledger.Violation($"sd controller: register 0x{offset:X} touched with its bus clock off");
        return false;
    }

    private void WriteControl(uint value)
    {
        bool wanted = (value & PowerOn) != 0;

        // The bus is not powered at a voltage the controller does not have.
        uint voltage = (value >> VoltageShift) & VoltageBits;
        bool has = voltage switch
        {
            7 => (Capabilities & (1u << 24)) != 0,
            6 => (Capabilities & (1u << 25)) != 0,
            5 => (Capabilities & (1u << 26)) != 0,
            _ => false,
        };
        if (wanted && (!has || PowerNeverTakes))
        {
            value &= ~PowerOn;
            wanted = false;
        }

        _control = value;
        if (wanted == _powerWanted)
        {
            return;
        }

        _powerWanted = wanted;
        _busPowered = false;
        if (!AsksNothing)
        {
            _powerRequest |= wanted ? BusOnAsked : BusOffAsked;
        }
    }

    private void WriteClock(uint value)
    {
        uint resets = value & ResetBits;
        _clock = value & ClockAndWaitBits;
        if (ResetNeverEnds)
        {
            _stuckResets |= resets;
        }

        if ((resets & ResetAll) != 0)
        {
            // A reset cuts the bus's power, which a controller whose bus has it asks for.
            if (_powerWanted && ResetWaitsForAnswer)
            {
                _stuckResets |= ResetAll;
            }

            _block = 0;
            _argument = 0;
            _clock = 0;
            _status = 0;
            _statusEnable = 0;
            _signalEnable = 0;
            _commandLineHeld = false;
            _dataLinesHeld = false;
            _data = null;
            WriteControl(0);
        }

        if ((resets & ResetCommandLine) != 0)
        {
            _commandLineHeld = false;
            _busyReads = 0;
        }

        if ((resets & ResetDataLines) != 0)
        {
            _dataLinesHeld = false;
            _data = null;
        }
    }

    /// <summary>The command register was written: the command goes out, if anything is there to send it.</summary>
    private void Send()
    {
        uint mode = _command & 0xFFFF;
        uint flags = (_command >> 16) & 0xFF;
        byte number = (byte)((_command >> 24) & 0x3F);
        bool withData = (flags & DataFollows) != 0;
        Commands.Add($"{number}:{_argument:X}");

        if (_commandLineHeld || (withData && (_dataLinesHeld || _data is not null)))
        {
            _ledger.Violation($"sd controller: command {number} sent on a line still held by the one before");
        }

        if (_busyReads > 0)
        {
            _ledger.Violation($"sd controller: command {number} sent while the command line read busy");
        }

        _busyReads = BusyReadsAfterCommand;

        // With no clock nothing moves, and nothing is ever reported.
        if (!CardClocked)
        {
            _commandLineHeld = true;
            return;
        }

        // The watch's own kernel never takes the voltage of this bus's lines in hand, and the
        // model has nothing to say of what the lines would do if it were.
        if ((VendorValue & PadVoltageSwitchable) != 0)
        {
            _ledger.Violation("sd controller: the voltage of the lines taken in hand, which the watch's kernel never does");
        }

        bool reaches = _busPowered && PinsWired && _card is not null;
        SdioModelAnswer? answer = reaches ? _card!.Command(number, _argument, _clocks.CoreHertz) : null;
        if ((flags & AnswerLengthBits) == 0)
        {
            Raise(CommandDone);
            return;
        }

        if (answer is null)
        {
            Fail(AnswerTimeout, withData);
            return;
        }

        if ((flags & CheckCrc) != 0 && !answer.IsChecked)
        {
            Fail(AnswerCrc, withData);
            return;
        }

        if ((flags & CheckNumber) != 0 && !answer.IsChecked)
        {
            Fail(AnswerNumber, withData);
            return;
        }

        _answer = answer.Value;
        Raise(CommandDone);
        if (!withData)
        {
            if (answer.Data is not null)
            {
                _ledger.Violation($"sd controller: command {number} brought data the controller was not told of");
            }

            return;
        }

        if ((mode & ReadsData) == 0)
        {
            _ledger.Violation($"sd controller: command {number} moves data in a direction the bench has no model of");
        }

        if ((Vendor3Value & AlternateBuffer) != 0)
        {
            _ledger.Violation("sd controller: data read with the buffer moved from its standard place");
        }

        uint length = _block & 0xFFF;
        uint count = _block >> 16;
        if (answer.Data is null)
        {
            Fail(DataTimeout, withData: true);
        }
        else if (count != 1 || length != (uint)answer.Data.Length)
        {
            Fail(length < (uint)answer.Data.Length ? DataCrc : DataTimeout, withData: true);
        }
        else
        {
            _data = answer.Data;
            _dataAt = 0;
            Raise(BufferReadable);
        }
    }

    private uint NextWord()
    {
        if (_data is null)
        {
            _ledger.Violation("sd controller: the data buffer read with nothing in it");
            return 0;
        }

        uint word = 0;
        for (int i = 0; i < 4 && _dataAt < _data.Length; i++)
        {
            word |= (uint)_data[_dataAt++] << (8 * i);
        }

        if (_dataAt >= _data.Length)
        {
            _data = null;
            Raise(TransferDone);
        }

        return word;
    }

    /// <summary>A status is kept only when it is enabled.</summary>
    private void Raise(uint status)
    {
        _status |= status & _statusEnable;
    }

    /// <summary>An error holds the lines of the command until they are reset.</summary>
    private void Fail(uint error, bool withData)
    {
        Raise(error);
        _commandLineHeld = true;
        _dataLinesHeld |= withData;
    }
}
