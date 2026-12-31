using System.Collections.Generic;

namespace GlieseOS.Drivers.Bench.Models;

/// <summary>
/// A model of an SD controller of the SW5100, as far as an SDIO card is found, read and
/// written with it: the standard registers a command goes through, with the buffer its
/// blocks of data go through a block at a time, and Qualcomm's handshake on power. It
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
    private const uint SecondControlRegister = 0x3C;
    private const uint CapabilitiesRegister = 0x40;
    private const uint VersionRegister = 0xFC;
    private const uint DelayLineSettings = 0x200;
    private const uint DelayLineStatus = 0x208;
    private const uint VendorSettings = 0x20C;
    private const uint VendorSettings2 = 0x210;
    private const uint CapabilitiesOverride = 0x21C;
    private const uint PowerRequest = 0x240;
    private const uint PowerRequestMask = 0x244;
    private const uint PowerRequestClear = 0x248;
    private const uint PowerAnswer = 0x24C;
    private const uint VendorSettings3 = 0x250;
    private const uint CoreVersionRegister = 0x318;

    private const uint CountsBlocks = 1u << 1;
    private const uint ReadsData = 1u << 4;
    private const uint ManyBlocks = 1u << 5;
    private const uint AnswerLengthBits = 0x3;
    private const uint CheckCrc = 0x08;
    private const uint CheckNumber = 0x10;
    private const uint DataFollows = 0x20;

    private const uint CommandLineBusy = 1u << 0;
    private const uint DataLinesBusy = 1u << 1;
    private const uint BufferTakesData = 1u << 10;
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
    private const uint BufferWritable = 1u << 4;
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
    private const uint DelayLineAtRest = (1u << 29) | (1u << 30);
    private const uint VendorValueAtPowerOn = 0xA9C;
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
    private byte[]? _written;
    private int _writtenAt;
    private uint _writtenArgument;
    private int _blockLength;
    private int _transfers;
    private bool _failsAtEnd;
    private int _blockWait;
    private int _blockCount;
    private int _inBuffer;
    private int _delivered;
    private bool _stalled;
    private int _settingAtClockStart;
    private int _blockResetsSeen;
    private uint? _delayLineAtPowerOn;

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

        // The card's clock is on its line whenever the controller sends it: this controller
        // is not told to stop it between commands.
        pins.Moves = pin => pin == _clockPin && CardClocked && _pins.HasFunction(_clockPin, _pinFunction);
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

    /// <summary>
    /// Which transfer of data fails, counted from 1 over the commands that move data from
    /// here on, and how: its data does not check, or never comes. 0 for none.
    /// </summary>
    public int FailTransfer { get; set; }

    public bool FailsWithTimeout { get; set; }

    /// <summary>
    /// The argument of a command with data that fails the same way, once: the first sent
    /// with it, or the one after <see cref="FailArgumentSkips"/> of them went through. Null
    /// for none. A command is named by its argument so that a check does not depend on how
    /// many came before it.
    /// </summary>
    public uint? FailArgument { get; set; }

    public int FailArgumentSkips { get; set; }

    /// <summary>How many times the command named fails before it goes through: once, unless told more.</summary>
    public int FailArgumentTimes { get; set; } = 1;

    /// <summary>
    /// The transfer that fails does so at its end, once its blocks have moved, as a write
    /// the card did not check does: the card takes none of it, and the controller says both
    /// that the data ended and that it failed.
    /// </summary>
    public bool FailsAtTheEnd { get; set; }

    /// <summary>
    /// How many of the next commands the controller takes and says nothing of, neither that
    /// they are done nor that no answer came: what the watch's did of its first question once.
    /// </summary>
    public int SilentCommands { get; set; }

    /// <summary>
    /// How many of the next commands the card answers end as the watch's first question did
    /// on four starts of nine: the answer is in the answer register, the command line is free
    /// again, and no status says the command is done.
    /// </summary>
    public int UnsaidAnswers { get; set; }

    /// <summary>How many commands the card answers go through before those.</summary>
    public int UnsaidAnswersSkips { get; set; }

    /// <summary>
    /// The same of every command the card answers, for as long as the delay line is not at
    /// rest (held in reset and powered down), or until a driver reset the whole controller.
    /// Neither is known to be what the watch's controller does: they are what a driver tries.
    /// </summary>
    public bool UnsaidUntilDelayLineRests { get; set; }

    public bool UnsaidUntilBlockReset { get; set; }

    /// <summary>
    /// The delay line's settings and status, Qualcomm's second settings and the word of the
    /// second control register, as a firmware could leave them. Made up: the watch's have not
    /// been read yet. A reset of the whole controller puts the settings back as they were.
    /// </summary>
    public uint DelayLineValue { get; set; } = 0x7642C;

    public uint DelayLineStatusValue { get; set; } = 0x80;

    public uint Vendor2Value { get; set; } = 0xF88218A8;

    public uint SecondControlValue { get; set; }

    /// <summary>Whether the delay line is held in reset and powered down.</summary>
    public bool DelayLineRests => (DelayLineValue & DelayLineAtRest) == DelayLineAtRest;

    /// <summary>
    /// How many reads of the state or of the status the lines take to move a block between
    /// the buffer and the card; 0 for no time at all.
    /// </summary>
    public int ReadsBetweenBlocks { get; set; }

    /// <summary>
    /// How many blocks the buffer holds. One that holds several says it is ready again as
    /// soon as a block was moved, for as long as it has room for one more, or another one
    /// waiting: its status is then raised for a block the driver may already have moved by
    /// the time it looks, and says nothing of the block after.
    /// </summary>
    public int BufferBlocks { get; set; } = 1;

    /// <summary>A buffer that moves the first block of a command and is never ready for a second.</summary>
    public bool NeverReadyAgain { get; set; }

    /// <summary>When not 0, the most bytes a command moves: one with more ends as <see cref="FailsWithTimeout"/> says, each time.</summary>
    public int MostDataBytes { get; set; }

    /// <summary>The commands that moved data, the blocks moved each way, and the most blocks one command moved.</summary>
    public int Transfers => _transfers;

    public int BlocksRead { get; private set; }

    public int BlocksWritten { get; private set; }

    public int MostBlocksInACommand { get; private set; }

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

                NextBlockComes();
                return (busy ? CommandLineBusy : 0)
                    | (_dataLinesHeld || _data is not null || _written is not null ? DataLinesBusy : 0)
                    | (_data is not null && HasBlock ? BufferHasData : 0)
                    | (_written is not null && HasRoom ? BufferTakesData : 0)
                    | (PinsWired ? LinesHigh : 0)
                    | OtherStateBits;
            case ControlRegister:
                return _control;
            case ClockRegister:
                bool stable = (_clock & InternalClock) != 0 && !InternalClockNeverSettles && _clocks.CoreClockRuns;
                return _clock | (stable ? InternalClockStable : 0) | _stuckResets;
            case StatusRegister:
                NextBlockComes();
                return _status | ((_status & ErrorBits) != 0 ? AnyError : 0);
            case StatusEnableRegister:
                return _statusEnable;
            case SignalEnableRegister:
                return _signalEnable;
            case SecondControlRegister:
                return SecondControlValue;
            case DelayLineSettings:
                return DelayLineValue;
            case DelayLineStatus:
                return DelayLineStatusValue;
            case VendorSettings2:
                return Vendor2Value;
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
            case BufferRegister:
                TakeWord(value);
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
            case DelayLineSettings:
                // The watch's own kernel changes these with the card's clock stopped.
                if (CardClocked)
                {
                    _ledger.Violation("sd controller: the delay line's settings changed with the card's clock on");
                }

                _delayLineAtPowerOn ??= DelayLineValue;
                DelayLineValue = value;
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
        if (_clocks.BlockResets != _blockResetsSeen)
        {
            _blockResetsSeen = _clocks.BlockResets;
            BackToPowerOn();
        }

        if (_clocks.BusClockRuns)
        {
            return true;
        }

        _ledger.Violation($"sd controller: register 0x{offset:X} touched with its bus clock off");
        return false;
    }

    /// <summary>The whole controller was reset: its registers are as at power-on, Qualcomm's too, and it asks nothing.</summary>
    private void BackToPowerOn()
    {
        _block = 0;
        _argument = 0;
        _command = 0;
        _answer = 0;
        _control = 0;
        _clock = 0;
        _stuckResets = 0;
        _status = 0;
        _statusEnable = 0;
        _signalEnable = 0;
        _powerRequest = 0;
        _powerWanted = false;
        _busPowered = false;
        _commandLineHeld = false;
        _dataLinesHeld = false;
        _busyReads = 0;
        _data = null;
        _written = null;
        EmptyBuffer();
        _failsAtEnd = false;
        VendorValue = VendorValueAtPowerOn;
        DelayLineValue = _delayLineAtPowerOn ?? DelayLineValue;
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
        bool ran = (_clock & InternalClock) != 0;
        _clock = value & ClockAndWaitBits;
        if (!ran && (_clock & InternalClock) != 0)
        {
            _settingAtClockStart = _clocks.SettingChanges;
        }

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
            _written = null;
            EmptyBuffer();
            _failsAtEnd = false;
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
            _written = null;
            EmptyBuffer();
            _failsAtEnd = false;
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

        if (_commandLineHeld || (withData && (_dataLinesHeld || _data is not null || _written is not null)))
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

        if (SilentCommands > 0)
        {
            SilentCommands--;
            _commandLineHeld = true;
            return;
        }

        // The watch's own kernel stops the controller's clock and starts it again each time
        // the core clock changes speed: a command sent without that is one it never sends.
        if (_clocks.SettingChanges != _settingAtClockStart)
        {
            _ledger.Violation($"sd controller: command {number} sent after the core clock changed speed, the controller's clock not stopped and started since");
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

        // The card answered, the answer is there, the line is free: and nothing says so.
        bool unsaid = (UnsaidUntilDelayLineRests && !DelayLineRests) || (UnsaidUntilBlockReset && _clocks.BlockResets == 0);
        if (!unsaid && UnsaidAnswers > 0 && UnsaidAnswersSkips-- <= 0)
        {
            UnsaidAnswers--;
            unsaid = true;
        }

        if (unsaid)
        {
            _answer = answer.Value;
            _busyReads = 0;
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

        if ((Vendor3Value & AlternateBuffer) != 0)
        {
            _ledger.Violation("sd controller: data moved with the buffer away from its standard place");
        }

        // The controller is told the length of a block and how many there are; more than
        // one is said in the mode too, and counted by the controller.
        int length = (int)(_block & 0xFFF);
        int count = (int)(_block >> 16);
        bool reads = (mode & ReadsData) != 0;
        if (length == 0 || count == 0 || (count > 1) != ((mode & ManyBlocks) != 0) || (count > 1 && (mode & CountsBlocks) == 0))
        {
            _ledger.Violation($"sd controller: command {number} with {count} blocks of {length} bytes and mode 0x{mode:X}");
        }

        _transfers++;
        bool fails = FailTransfer > 0 && --FailTransfer == 0;
        if (FailArgument == _argument && FailArgumentSkips-- <= 0)
        {
            fails = true;
            if (--FailArgumentTimes <= 0)
            {
                FailArgument = null;
            }
        }

        if (MostDataBytes > 0 && length * count > MostDataBytes)
        {
            fails = true;
        }
        byte[]? data = answer.Data;
        int moved = reads ? data?.Length ?? 0 : answer.Takes;
        _failsAtEnd = fails && FailsAtTheEnd;
        EmptyBuffer();
        _blockCount = count;
        if (fails && !FailsAtTheEnd)
        {
            Fail(FailsWithTimeout ? DataTimeout : DataCrc, withData: true);
        }
        else if (moved == 0 || reads != (data is not null))
        {
            // The card moves nothing, or the other way: the controller waits for nothing.
            Fail(DataTimeout, withData: true);
        }
        else if (length * count != moved || (count > 1 && length != answer.BlockLength))
        {
            Fail(length * count < moved ? DataCrc : DataTimeout, withData: true);
        }
        else if (reads)
        {
            _data = data;
            _dataAt = 0;
            _blockLength = length;
            BlocksRead += count;
            MostBlocksInACommand = System.Math.Max(MostBlocksInACommand, count);

            // The first block is there; a buffer with room for more has the lines bring the next.
            _inBuffer = 1;
            _delivered = 1;
            if (ReadsBetweenBlocks > 0 && BufferBlocks > 1 && count > 1)
            {
                _blockWait = ReadsBetweenBlocks;
            }

            Raise(BufferReadable);
        }
        else
        {
            _written = new byte[moved];
            _writtenAt = 0;
            _writtenArgument = _argument;
            _blockLength = length;
            BlocksWritten += count;
            MostBlocksInACommand = System.Math.Max(MostBlocksInACommand, count);
            Raise(BufferWritable);
        }
    }

    /// <summary>Whether the buffer holds a whole block to read.</summary>
    private bool HasBlock => _inBuffer > 0 && !_stalled;

    /// <summary>Whether the buffer has room for a block to write.</summary>
    private bool HasRoom => _inBuffer < BufferBlocks && !_stalled;

    private void EmptyBuffer()
    {
        _blockWait = 0;
        _inBuffer = 0;
        _delivered = 0;
        _stalled = false;
    }

    /// <summary>A read of the state or of the status: the block on the lines is that much nearer its end.</summary>
    private void NextBlockComes()
    {
        if (_blockWait == 0 || --_blockWait > 0)
        {
            return;
        }

        if (_written is not null)
        {
            // A block left for the card. A buffer that was full has room again, and says so.
            bool wasFull = _inBuffer >= BufferBlocks;
            _inBuffer--;
            if (wasFull)
            {
                Raise(BufferWritable);
            }

            if (_inBuffer > 0)
            {
                _blockWait = ReadsBetweenBlocks;
            }
        }
        else if (_data is not null)
        {
            // A block came from the card. A buffer that was empty has one to read, and says so.
            bool wasEmpty = _inBuffer == 0;
            _inBuffer++;
            _delivered++;
            if (wasEmpty)
            {
                Raise(BufferReadable);
            }

            if (_inBuffer < BufferBlocks && _delivered < _blockCount)
            {
                _blockWait = ReadsBetweenBlocks;
            }
        }
    }

    /// <summary>A block was written to the buffer and another follows.</summary>
    private void BlockWritten()
    {
        if (NeverReadyAgain)
        {
            _stalled = true;
            return;
        }

        if (ReadsBetweenBlocks <= 0)
        {
            // It left at once: ready again, which is said again.
            Raise(BufferWritable);
            return;
        }

        _inBuffer++;
        if (_inBuffer == 1)
        {
            _blockWait = ReadsBetweenBlocks;
        }

        // Room for one more: ready again at once, said for the block that follows.
        if (_inBuffer < BufferBlocks)
        {
            Raise(BufferWritable);
        }
    }

    /// <summary>A block was read from the buffer and another follows.</summary>
    private void BlockRead()
    {
        if (NeverReadyAgain)
        {
            _stalled = true;
            return;
        }

        if (ReadsBetweenBlocks <= 0)
        {
            // The next is there at once, which is said again.
            Raise(BufferReadable);
            return;
        }

        _inBuffer--;
        if (_inBuffer > 0)
        {
            // Another one waited behind it: said again at once.
            Raise(BufferReadable);
        }

        if (_blockWait == 0 && _delivered < _blockCount)
        {
            _blockWait = ReadsBetweenBlocks;
        }
    }

    /// <summary>The last block went through: the data ended, well or not.</summary>
    /// <returns>Whether it ended well.</returns>
    private bool DataEnded()
    {
        Raise(TransferDone);
        if (!_failsAtEnd)
        {
            return true;
        }

        _failsAtEnd = false;
        Fail(FailsWithTimeout ? DataTimeout : DataCrc, withData: true);
        return false;
    }

    private uint NextWord()
    {
        if (_data is null)
        {
            _ledger.Violation("sd controller: the data buffer read with nothing in it");
            return 0;
        }

        if (!HasBlock)
        {
            // What a controller gives then is not the block: nothing moves.
            _ledger.Violation("sd controller: the data buffer read before its next block was there");
            return 0;
        }

        // A word never holds bytes of two blocks.
        int blockEnd = ((_dataAt / _blockLength) + 1) * _blockLength;
        uint word = 0;
        for (int i = 0; i < 4 && _dataAt < blockEnd; i++)
        {
            word |= (uint)_data[_dataAt++] << (8 * i);
        }

        if (_dataAt >= _data.Length)
        {
            _data = null;
            EmptyBuffer();
            DataEnded();
        }
        else if (_dataAt == blockEnd)
        {
            BlockRead();
        }

        return word;
    }

    private void TakeWord(uint word)
    {
        if (_written is null)
        {
            _ledger.Violation("sd controller: the data buffer written with no data asked for");
            return;
        }

        if (!HasRoom)
        {
            // A controller takes nothing then: the word is lost.
            _ledger.Violation("sd controller: the data buffer written before it had room for the next block");
            return;
        }

        int blockEnd = ((_writtenAt / _blockLength) + 1) * _blockLength;
        for (int i = 0; i < 4 && _writtenAt < blockEnd; i++)
        {
            _written[_writtenAt++] = (byte)(word >> (8 * i));
        }

        if (_writtenAt >= _written.Length)
        {
            byte[] data = _written;
            _written = null;
            EmptyBuffer();
            if (DataEnded())
            {
                _card!.Written(_writtenArgument, data);
            }
        }
        else if (_writtenAt == blockEnd)
        {
            BlockWritten();
        }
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
