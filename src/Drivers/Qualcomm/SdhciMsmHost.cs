using System;
using GlieseOS.Drivers.Sdio;

namespace GlieseOS.Drivers.Qualcomm;

/// <summary>
/// An SD controller of the SW5100: a standard SD host controller with Qualcomm's registers
/// beside it. It is brought up for an SDIO card and then sends one command at a time, with
/// the blocks of data the command moves.
/// <para>
/// Nothing here waits for an interrupt: the controller is told to raise none, and its status
/// is read until the command is over. Its registers are read and written 32 bits at a time,
/// the narrower ones with their neighbours kept as they read. Data goes through the
/// controller's buffer a block at a time, four bytes a register: no memory is handed to the
/// controller to fill by itself.
/// </para>
/// <para>
/// Qualcomm's part is a handshake on power. When the bus is powered, the controller asks for
/// the regulators to be switched and waits to be told they were. The regulators of the
/// watch's WiFi are not the processor's to switch here, so the answer is always that it is
/// done.
/// </para>
/// </summary>
internal sealed class SdhciMsmHost : ISdioHost
{
    /// <summary>The block's length (11:0) and how many blocks (31:16).</summary>
    private const uint BlockRegister = 0x04;
    private const int BlockCountShift = 16;

    private const uint ArgumentRegister = 0x08;

    /// <summary>How data moves (15:0) and the command (31:16); the command goes out when this is written.</summary>
    private const uint CommandRegister = 0x0C;
    private const uint CountsBlocks = 1u << 1;
    private const uint ReadsData = 1u << 4;
    private const uint ManyBlocks = 1u << 5;
    private const int CommandFlagsShift = 16;
    private const int CommandNumberShift = 24;

    /// <summary>A command's flags: the length of its answer, what is checked in it, and that data follows.</summary>
    private const uint ShortAnswer = 0x02;
    private const uint CheckCrc = 0x08;
    private const uint CheckNumber = 0x10;
    private const uint DataFollows = 0x20;

    private const uint AnswerRegister = 0x10;
    private const uint BufferRegister = 0x20;

    /// <summary>What the controller is doing, and the levels of the card's lines.</summary>
    private const uint StateRegister = 0x24;
    private const uint CommandLineBusy = 1u << 0;
    private const uint DataLinesBusy = 1u << 1;

    /// <summary>The bus's width and speed (7:0) and its power (15:8).</summary>
    private const uint ControlRegister = 0x28;
    private const int PowerShift = 8;
    private const uint PowerBits = 0xFF;
    private const uint PowerOn = 0x01;
    private const uint ThreeVolts = 0x0C;

    /// <summary>The clock (15:0), how long data is waited for (23:16) and the resets (31:24).</summary>
    private const uint ClockRegister = 0x2C;
    private const uint ClockBits = 0xFFFF;
    private const uint InternalClock = 1u << 0;
    private const uint InternalClockStable = 1u << 1;
    private const uint CardClock = 1u << 2;
    private const int DataWaitShift = 16;
    private const uint DataWaitBits = 0xF;
    private const uint LongestDataWait = 0xE;
    private const uint ResetAll = 1u << 24;
    private const uint ResetCommandLine = 1u << 25;
    private const uint ResetDataLines = 1u << 26;

    /// <summary>What happened, which bits of it are kept, and which raise an interrupt.</summary>
    private const uint StatusRegister = 0x30;
    private const uint StatusEnableRegister = 0x34;
    private const uint SignalEnableRegister = 0x38;
    private const uint CommandDone = 1u << 0;
    private const uint TransferDone = 1u << 1;
    private const uint BufferWritable = 1u << 4;
    private const uint BufferReadable = 1u << 5;
    private const uint AnswerTimeout = 1u << 16;
    private const uint AnswerCrc = 1u << 17;
    private const uint AnswerEndBit = 1u << 18;
    private const uint AnswerNumber = 1u << 19;
    private const uint DataTimeout = 1u << 20;
    private const uint DataCrc = 1u << 21;
    private const uint DataEndBit = 1u << 22;
    private const uint AnswerErrors = AnswerTimeout | AnswerCrc | AnswerEndBit | AnswerNumber;
    private const uint DataErrors = DataTimeout | DataCrc | DataEndBit;
    private const uint Watched = CommandDone | TransferDone | BufferWritable | BufferReadable | AnswerErrors | DataErrors;
    private const uint EveryStatus = 0xFFFFFFFF;

    /// <summary>The errors of the commands the controller sends by itself (15:0) and its second control register (31:16). Only read, for a log.</summary>
    private const uint SecondControlRegister = 0x3C;

    /// <summary>What the controller can do: among it, its longest block (17:16) and the voltages (3.0 V is bit 25, 1.8 V bit 26).</summary>
    private const uint CapabilitiesRegister = 0x40;
    private const int LongestBlockShift = 16;
    private const uint LongestBlockBits = 0x3;
    private const int ShortestLongestBlock = 512;
    private const uint CanThreeVolts = 1u << 25;
    private const uint CanLowVoltage = 1u << 26;

    /// <summary>The version of the standard the controller follows, in 31:16.</summary>
    private const uint VersionRegister = 0xFC;
    private const int VersionShift = 16;

    /// <summary>
    /// The delay line Qualcomm puts on the card's clock for the fast modes: its settings and
    /// its status. Under 100 MHz the watch's own kernel holds it in reset and powers it down
    /// each time it sets the bus up, the card's clock stopped: the clock that comes back from
    /// the line is then the one an answer is read with. A reset of the controller is not
    /// known to undo what the boot firmware left there.
    /// </summary>
    private const uint DelayLineSettings = 0x200;
    private const uint DelayLineStatus = 0x208;
    private const uint DelayLinePoweredDown = 1u << 29;
    private const uint DelayLineInReset = 1u << 30;

    /// <summary>More of Qualcomm's settings. Only read, for a log.</summary>
    private const uint VendorSettings2 = 0x210;

    /// <summary>
    /// Qualcomm's own settings: the value they are started from, and the bit that says the
    /// card's lines are on 1.8 V, set after a power request as the watch's own kernel sets it.
    /// </summary>
    private const uint VendorSettings = 0x20C;
    private const uint VendorSettingsAtStart = 0xA9C;
    private const uint PadOnLowVoltage = 1u << 16;

    /// <summary>Where what the controller says it can do is changed.</summary>
    private const uint CapabilitiesOverride = 0x21C;

    /// <summary>The power handshake: what is asked, which requests raise an interrupt, where one is cleared, where it is answered.</summary>
    private const uint PowerRequest = 0x240;
    private const uint PowerRequestMask = 0x244;
    private const uint PowerRequestClear = 0x248;
    private const uint PowerAnswer = 0x24C;
    private const uint BusOffAsked = 1u << 0;
    private const uint BusOnAsked = 1u << 1;
    private const uint PadLowAsked = 1u << 2;
    private const uint PadHighAsked = 1u << 3;
    private const uint EveryRequest = 0xF;
    private const uint BusDone = 1u << 0;
    private const uint PadDone = 1u << 2;
    private const int ClearTries = 10;
    private const uint ClearStepMicroseconds = 10;

    /// <summary>More of Qualcomm's settings: bit 10 moves the data buffer elsewhere, and is cleared.</summary>
    private const uint VendorSettings3 = 0x250;
    private const uint AlternateBuffer = 1u << 10;

    /// <summary>The version of Qualcomm's block.</summary>
    private const uint CoreVersionRegister = 0x318;

    /// <summary>How long each step is given, and how often it is asked about.</summary>
    private const uint ResetWaitMicroseconds = 100000;
    private const uint ClockWaitMicroseconds = 150000;
    private const uint PowerWaitMicroseconds = 100000;
    private const uint LinesWaitMicroseconds = 100000;
    private const uint AnswerWaitMicroseconds = 100000;
    private const uint DataWaitMicroseconds = 500000;
    private const uint StepMicroseconds = 50;

    /// <summary>The time the bus is given after its power and after its clock.</summary>
    private const uint SettleMicroseconds = 10000;

    /// <summary>The pause before a command whose CRC is checked when the one before had none.</summary>
    private const uint AfterUncheckedMicroseconds = 8;

    /// <summary>The most blocks one command moves: the count is 16 bits wide.</summary>
    private const int MostBlocks = 0xFFFF;

    private readonly IRegisters _registers;
    private readonly Sw5100SdccClocks _clocks;
    private readonly IDelay _delay;
    private readonly IDriverLog _log;

    /// <summary>How many answers to a power request are named in the log.</summary>
    private const int RequestsLogged = 4;

    private uint _capabilities;
    private bool _lastWasUnchecked;
    private bool _readAtFirstStart;

    /// <param name="registers">The controller's registers, from its base.</param>
    /// <param name="clocks">The controller's clocks, already on: the generator of its core clock sets the card's speed.</param>
    public SdhciMsmHost(IRegisters registers, Sw5100SdccClocks clocks, IDelay delay, IDriverLog log)
    {
        _registers = registers;
        _clocks = clocks;
        _delay = delay;
        _log = log;
    }

    /// <inheritdoc/>
    public int LongestBlock { get; private set; } = ShortestLongestBlock;

    /// <summary>The commands sent since the start, and the ones that did not go through.</summary>
    public int Commands { get; private set; }

    public int Failures { get; private set; }

    /// <summary>The command that last failed, and what the controller's status read then.</summary>
    public byte LastFailedCommand { get; private set; }

    public uint LastFailedStatus { get; private set; }

    /// <summary>
    /// The controller's state and its answer register when that command was given up, read
    /// before its lines were reset: a command line still busy then is a command that never
    /// ended, a free one with an answer is a command that ended and was not reported.
    /// </summary>
    public uint LastFailedState { get; private set; }

    public uint LastFailedAnswer { get; private set; }

    /// <summary>
    /// For a command lost with its data: how many of its blocks had gone through the buffer
    /// and how many it had. As many as it had is a command whose end was never said; none
    /// is a buffer that was never ready. Both 0 for a command lost before its data.
    /// </summary>
    public int LastFailedMoved { get; private set; }

    public int LastFailedBlocks { get; private set; }

    /// <summary>The commands that did not go through since the last <see cref="Start"/>, the first of them and the state then.</summary>
    public int FailuresSinceStart { get; private set; }

    public byte FirstFailedCommand { get; private set; }

    public uint FirstFailedState { get; private set; }

    /// <summary>Whether the command line was free when the last lost command was given up: a command that ended and was not reported.</summary>
    public bool LastLossLeftLineFree => (LastFailedState & CommandLineBusy) == 0;

    /// <summary>
    /// What the controller read at its first start, before anything was written to it: the
    /// delay line's settings and status, Qualcomm's second settings, and the word of the
    /// second control register. What the boot firmware left.
    /// </summary>
    public uint DelayLineAtStart { get; private set; }

    public uint DelayLineStatusAtStart { get; private set; }

    public uint VendorSettings2AtStart { get; private set; }

    public uint SecondControlAtStart { get; private set; }

    /// <summary>Set for a start that only says how it ended and what was asked of the regulators: one that is a second try.</summary>
    public bool Quiet { get; set; }

    /// <summary>
    /// Set for a start that puts the delay line to rest before it gives the card its clock, as
    /// the watch's own kernel does. Not done at the first start: the watch found its card
    /// without it on five starts of nine, and what changes the four others is what is looked for.
    /// </summary>
    public bool RestsDelayLine { get; set; }

    /// <summary>The power requests answered since the start, and whether they only showed once unmasked.</summary>
    public int PowerRequests { get; private set; }

    public bool PowerRequestsNeedMask { get; private set; }

    /// <summary>The controller's state register, which holds the levels of the card's lines in 24:20.</summary>
    public uint State => _registers.Read32(StateRegister);

    /// <summary>
    /// Brings the controller up: reset, power on the bus with Qualcomm's handshake, clock to
    /// the card. Its clocks run before this is called.
    /// </summary>
    /// <returns>Null once a command can be sent, else the step that did not pass.</returns>
    public string? Start()
    {
        FailuresSinceStart = 0;
        if (!_readAtFirstStart)
        {
            _readAtFirstStart = true;
            DelayLineAtStart = _registers.Read32(DelayLineSettings);
            DelayLineStatusAtStart = _registers.Read32(DelayLineStatus);
            VendorSettings2AtStart = _registers.Read32(VendorSettings2);
            SecondControlAtStart = _registers.Read32(SecondControlRegister);
        }

        Say("sdhc: reading");
        uint version = _registers.Read32(VersionRegister) >> VersionShift;
        uint capabilities = _registers.Read32(CapabilitiesRegister);
        uint core = _registers.Read32(CoreVersionRegister);
        Say($"sdhc: ver {version:X} {core:X}");
        Say($"sdhc: caps {capabilities:X}");

        // What the watch's own kernel writes before anything else: Qualcomm's settings at
        // their starting value, the data buffer in its standard place, and 3.0 V added to what
        // the controller says it can do. The chip is told 3 V and its lines stay on 1.8 V.
        _capabilities = capabilities | CanThreeVolts;

        // The longest block is 512 bytes, doubled once or twice; the fourth value means nothing.
        uint longest = (capabilities >> LongestBlockShift) & LongestBlockBits;
        LongestBlock = ShortestLongestBlock << (longest == LongestBlockBits ? 0 : (int)longest);
        _registers.Write32(VendorSettings, VendorSettingsAtStart);
        _registers.Write32(VendorSettings3, _registers.Read32(VendorSettings3) & ~AlternateBuffer);
        _registers.Write32(CapabilitiesOverride, _capabilities);

        // A request left from before the kernel is answered before anything is asked.
        AnswerPowerRequest();

        // A reset of a controller whose bus has power asks for the power to be cut: the
        // request is answered while the reset is waited for.
        Say("sdhc: reset");
        _registers.Write32(ClockRegister, _registers.Read32(ClockRegister) | ResetAll);
        bool ended = false;
        for (uint waited = 0; !ended && waited <= ResetWaitMicroseconds; waited += StepMicroseconds)
        {
            AnswerPowerRequest();
            ended = (_registers.Read32(ClockRegister) & ResetAll) == 0;
            if (!ended)
            {
                _delay.Wait(StepMicroseconds);
            }
        }

        if (!ended)
        {
            return $"sd controller reset never ends ({_registers.Read32(ClockRegister):X})";
        }

        AnswerPowerRequest();

        // Every status that is read is kept, and none raises an interrupt.
        _registers.Write32(SignalEnableRegister, 0);
        _registers.Write32(StatusEnableRegister, Watched);
        _registers.Write32(StatusRegister, EveryStatus);

        Say("sdhc: power");
        uint control = _registers.Read32(ControlRegister) & ~(PowerBits << PowerShift);
        _registers.Write32(ControlRegister, control | ((ThreeVolts | PowerOn) << PowerShift));
        if (!WaitForPowerRequest())
        {
            // The watch's own kernel goes on as well when the request does not come.
            _log.Stage($"sdhc: no power request {_registers.Read32(PowerRequest):X} {_registers.Read32(PowerRequestMask):X}");
        }

        // Whether the power took is not checked here, as the watch's own kernel does not: the
        // register is in the log, and a bus without power has no card that answers.
        _delay.Wait(SettleMicroseconds);

        // The card's clock is still stopped here, as it is when the watch's own kernel does this.
        if (RestsDelayLine)
        {
            RestDelayLine();
        }

        // The card's clock is the core clock itself: no divider is set here.
        Say("sdhc: clock");
        uint clock = _registers.Read32(ClockRegister) & ~(ClockBits | (DataWaitBits << DataWaitShift));
        clock |= LongestDataWait << DataWaitShift;
        _registers.Write32(ClockRegister, clock);
        _registers.Write32(ClockRegister, clock | InternalClock);
        if (!Rises(ClockRegister, InternalClockStable, ClockWaitMicroseconds))
        {
            return $"sd clock never settles ({_registers.Read32(ClockRegister):X})";
        }

        _registers.Write32(ClockRegister, clock | InternalClock | CardClock);
        _delay.Wait(SettleMicroseconds);
        _log.Stage($"sdhc: on {_registers.Read32(ControlRegister):X} {_registers.Read32(StateRegister):X} {_registers.Read32(VendorSettings):X}");
        return null;
    }

    /// <inheritdoc/>
    public string? SetSpeed(bool fast)
    {
        // The watch's own kernel changes the generator's setting, then stops the card's clock
        // and starts it again: the internal clock, once it is stable the card's.
        string? failure = _clocks.SetSpeed(fast);
        if (failure is not null)
        {
            return failure;
        }

        uint clock = _registers.Read32(ClockRegister) & ~ClockBits;
        _registers.Write32(ClockRegister, clock);
        _registers.Write32(ClockRegister, clock | InternalClock);
        if (!Rises(ClockRegister, InternalClockStable, ClockWaitMicroseconds))
        {
            return $"sd clock never settles ({_registers.Read32(ClockRegister):X})";
        }

        _registers.Write32(ClockRegister, clock | InternalClock | CardClock);
        _delay.Wait(SettleMicroseconds);
        return null;
    }

    /// <inheritdoc/>
    public SdioStatus Send(byte command, uint argument, SdioAnswer answer, out uint value)
    {
        return Run(command, argument, answer, Span<byte>.Empty, ReadOnlySpan<byte>.Empty, 0, out value);
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentOutOfRangeException">No block has that length, or the data is not a whole number of blocks.</exception>
    public SdioStatus Read(byte command, uint argument, SdioAnswer answer, Span<byte> data, int blockLength, out uint value)
    {
        CheckBlocks(data.Length, blockLength);
        return Run(command, argument, answer, data, ReadOnlySpan<byte>.Empty, blockLength, out value);
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentOutOfRangeException">No block has that length, or the data is not a whole number of blocks.</exception>
    public SdioStatus Write(byte command, uint argument, SdioAnswer answer, ReadOnlySpan<byte> data, int blockLength, out uint value)
    {
        CheckBlocks(data.Length, blockLength);
        return Run(command, argument, answer, Span<byte>.Empty, data, blockLength, out value);
    }

    private void CheckBlocks(int length, int blockLength)
    {
        if (blockLength <= 0 || blockLength > LongestBlock)
        {
            throw new ArgumentOutOfRangeException(nameof(blockLength), "A block has 1 byte to the controller's longest.");
        }

        if (length == 0 || length % blockLength != 0 || length / blockLength > MostBlocks)
        {
            throw new ArgumentOutOfRangeException(nameof(length), "Data is a whole number of blocks, 1 to 65535.");
        }
    }

    /// <param name="received">Where the blocks a command reads go; empty for one that reads none.</param>
    /// <param name="sent">The blocks a command writes; empty for one that writes none.</param>
    private SdioStatus Run(byte command, uint argument, SdioAnswer answer, Span<byte> received, ReadOnlySpan<byte> sent, int blockLength, out uint value)
    {
        value = 0;
        Commands++;

        bool writes = sent.Length > 0;
        int length = writes ? sent.Length : received.Length;
        bool withData = length > 0;
        int blocks = withData ? length / blockLength : 0;

        uint busy = withData ? CommandLineBusy | DataLinesBusy : CommandLineBusy;
        if (!Settles(StateRegister, busy, LinesWaitMicroseconds))
        {
            return Fail(command, SdioStatus.HostStuck, withData);
        }

        uint flags = answer switch
        {
            SdioAnswer.Checked => ShortAnswer | CheckCrc | CheckNumber,
            SdioAnswer.Unchecked => ShortAnswer,
            _ => 0,
        };
        uint mode = 0;
        if (withData)
        {
            // The controller counts the blocks, as the watch's own kernel has it count them
            // for one block as for many.
            _registers.Write32(BlockRegister, ((uint)blocks << BlockCountShift) | (uint)blockLength);
            flags |= DataFollows;
            mode = CountsBlocks | (blocks > 1 ? ManyBlocks : 0) | (writes ? 0 : ReadsData);
        }

        if (_lastWasUnchecked && (flags & CheckCrc) != 0)
        {
            _delay.Wait(AfterUncheckedMicroseconds);
        }

        _lastWasUnchecked = answer == SdioAnswer.Unchecked;
        _registers.Write32(StatusRegister, EveryStatus);
        _registers.Write32(ArgumentRegister, argument);
        _registers.Write32(CommandRegister, mode | (flags << CommandFlagsShift) | ((uint)command << CommandNumberShift));

        uint status = WaitFor(CommandDone | AnswerErrors, AnswerWaitMicroseconds);
        if ((status & AnswerErrors) != 0)
        {
            return Fail(command, (status & AnswerTimeout) != 0 ? SdioStatus.NoAnswer : SdioStatus.BadAnswer, withData);
        }

        if ((status & CommandDone) == 0)
        {
            return Fail(command, SdioStatus.HostStuck, withData);
        }

        _registers.Write32(StatusRegister, CommandDone);
        if (answer != SdioAnswer.None)
        {
            value = _registers.Read32(AnswerRegister);
        }

        if (!withData)
        {
            return SdioStatus.Done;
        }

        // The buffer says each time it holds a block, or has room for one. That is
        // acknowledged, then one block is moved, and the next waits to be said in its turn:
        // the order the controller's specification gives. A block moved on the buffer's
        // state alone leaves its own word unacknowledged, which then reads as the word for a
        // block the buffer is not ready for: the watch's controller lost the first piece of
        // the firmware that way, the first command it was ever given more than one block in.
        uint ready = writes ? BufferWritable : BufferReadable;
        for (int moved = 0; moved < blocks; moved++)
        {
            status = WaitFor(ready | DataErrors, DataWaitMicroseconds);
            if ((status & DataErrors) != 0 || (status & ready) == 0)
            {
                return FailData(command, status, moved, blocks);
            }

            _registers.Write32(StatusRegister, ready);
            int at = moved * blockLength;
            if (writes)
            {
                WriteBlock(sent.Slice(at, blockLength));
            }
            else
            {
                ReadBlock(received.Slice(at, blockLength));
            }
        }

        status = WaitFor(TransferDone | DataErrors, DataWaitMicroseconds);
        if ((status & DataErrors) != 0 || (status & TransferDone) == 0)
        {
            return FailData(command, status, blocks, blocks);
        }

        _registers.Write32(StatusRegister, TransferDone);
        return SdioStatus.Done;
    }

    /// <summary>Takes a block out of the buffer, four bytes at a time, the first in the low byte.</summary>
    private void ReadBlock(Span<byte> block)
    {
        for (int i = 0; i < block.Length; i += 4)
        {
            uint word = _registers.Read32(BufferRegister);
            for (int j = 0; j < 4 && i + j < block.Length; j++)
            {
                block[i + j] = (byte)(word >> (8 * j));
            }
        }
    }

    /// <summary>Puts a block in the buffer, four bytes at a time, the first in the low byte.</summary>
    private void WriteBlock(ReadOnlySpan<byte> block)
    {
        for (int i = 0; i < block.Length; i += 4)
        {
            uint word = 0;
            for (int j = 0; j < 4 && i + j < block.Length; j++)
            {
                word |= (uint)block[i + j] << (8 * j);
            }

            _registers.Write32(BufferRegister, word);
        }
    }

    /// <summary>
    /// Says what the controller read of the commands lost since its start: how many, the first
    /// of them and the state then, the state and the answer register at the last.
    /// </summary>
    /// <param name="withRegisters">
    /// Also what a command needs: which statuses are kept, the clock and the power registers,
    /// and what is asked of the regulators with its mask.
    /// </param>
    public void ReportLost(bool withRegisters)
    {
        _log.Stage($"sdhc: lost {FailuresSinceStart}, first {FirstFailedCommand} {FirstFailedState:X}");
        _log.Stage($"sdhc: last {LastFailedState:X} {LastFailedAnswer:X}");
        if (!withRegisters)
        {
            return;
        }

        _log.Stage($"sdhc: sees {_registers.Read32(StatusEnableRegister):X} {_registers.Read32(ClockRegister):X} {_registers.Read32(ControlRegister):X}");
        _log.Stage($"sdhc: asks {_registers.Read32(PowerRequest):X} {_registers.Read32(PowerRequestMask):X}");
        _log.Stage($"sdhc: dll {_registers.Read32(DelayLineSettings):X} {_registers.Read32(DelayLineStatus):X}");
        _log.Stage($"sdhc: more {_registers.Read32(VendorSettings2):X} {_registers.Read32(SecondControlRegister):X}");
    }

    /// <summary>Holds the delay line in reset, then powers it down: two writes, as the watch's own kernel makes them.</summary>
    private void RestDelayLine()
    {
        _registers.Write32(DelayLineSettings, _registers.Read32(DelayLineSettings) | DelayLineInReset);
        _registers.Write32(DelayLineSettings, _registers.Read32(DelayLineSettings) | DelayLinePoweredDown);
        _log.Stage($"sdhc: dll now {_registers.Read32(DelayLineSettings):X}");
    }

    /// <summary>A stage of the start that a second try does not say again.</summary>
    private void Say(string text)
    {
        if (!Quiet)
        {
            _log.Stage(text);
        }
    }

    /// <summary>What the last lost command was, and what the controller read then: for a log.</summary>
    public string LastLoss => $"sdhc: {LastFailedCommand} lost {LastFailedStatus:X} {LastFailedState:X} {LastFailedAnswer:X} {LastFailedMoved}/{LastFailedBlocks}";

    /// <summary>Notes a command lost while its data moved: how far the data got, then as any other.</summary>
    /// <param name="status">The controller's status when it was given up.</param>
    private SdioStatus FailData(byte command, uint status, int moved, int blocks)
    {
        SdioStatus how = Fail(command, (status & (DataCrc | DataEndBit)) != 0 ? SdioStatus.BadData : SdioStatus.NoData, true);
        LastFailedMoved = moved;
        LastFailedBlocks = blocks;
        return how;
    }

    /// <summary>
    /// Notes a command that failed and frees the lines it held: the controller keeps a line
    /// busy after an error until that line is reset.
    /// </summary>
    private SdioStatus Fail(byte command, SdioStatus status, bool withData)
    {
        Failures++;
        LastFailedCommand = command;
        LastFailedMoved = 0;
        LastFailedBlocks = 0;
        LastFailedStatus = _registers.Read32(StatusRegister);
        LastFailedState = _registers.Read32(StateRegister);
        LastFailedAnswer = _registers.Read32(AnswerRegister);
        if (FailuresSinceStart++ == 0)
        {
            FirstFailedCommand = command;
            FirstFailedState = LastFailedState;
        }

        uint lines = withData ? ResetCommandLine | ResetDataLines : ResetCommandLine;
        _registers.Write32(ClockRegister, _registers.Read32(ClockRegister) | lines);
        Settles(ClockRegister, lines, ResetWaitMicroseconds);
        _registers.Write32(StatusRegister, EveryStatus);
        return status;
    }

    /// <summary>Waits for the request the power-on raises, unmasking the requests when none shows.</summary>
    private bool WaitForPowerRequest()
    {
        if (PowerRequestShows())
        {
            return true;
        }

        // The watch's own kernel unmasks the requests before it powers the bus. Their status
        // was expected to read without that; when it does not, they are unmasked. Nothing is
        // there to take the interrupt, and the request is cleared as soon as it is read.
        _registers.Write32(PowerRequestMask, EveryRequest);
        PowerRequestsNeedMask = true;
        return PowerRequestShows();
    }

    private bool PowerRequestShows()
    {
        for (uint waited = 0; waited <= PowerWaitMicroseconds; waited += StepMicroseconds)
        {
            if (AnswerPowerRequest())
            {
                return true;
            }

            _delay.Wait(StepMicroseconds);
        }

        return false;
    }

    /// <summary>Answers what the controller asks of the regulators, when it asks: that it is done.</summary>
    /// <returns>False when nothing was asked.</returns>
    private bool AnswerPowerRequest()
    {
        uint asked = _registers.Read32(PowerRequest) & EveryRequest;
        if (asked == 0)
        {
            return false;
        }

        // Cleared first, again while it still reads, then answered.
        _registers.Write32(PowerRequestClear, asked);
        for (int i = 0; i < ClearTries && (_registers.Read32(PowerRequest) & asked) != 0; i++)
        {
            _registers.Write32(PowerRequestClear, asked);
            _delay.Wait(ClearStepMicroseconds);
        }

        uint answer = 0;
        if ((asked & (BusOffAsked | BusOnAsked)) != 0)
        {
            answer |= BusDone;
        }

        if ((asked & (PadLowAsked | PadHighAsked)) != 0)
        {
            answer |= PadDone;
        }

        _registers.Write32(PowerAnswer, answer);

        // The watch's own kernel then marks the lines as on 1.8 V, when that was asked or when
        // the controller says it can do 1.8 V: it never marks this bus's lines as on 3 V.
        bool high = (asked & BusOnAsked) != 0;
        if ((asked & (BusOffAsked | PadLowAsked)) != 0)
        {
            high = false;
        }

        if ((asked & PadHighAsked) != 0)
        {
            high = true;
        }

        uint settings = _registers.Read32(VendorSettings);
        if ((!high || (_capabilities & CanLowVoltage) != 0) && (settings & PadOnLowVoltage) == 0)
        {
            _registers.Write32(VendorSettings, settings | PadOnLowVoltage);
        }

        if (++PowerRequests <= RequestsLogged)
        {
            _log.Stage($"sdhc: asked {asked:X}, answered {answer:X}");
        }

        return true;
    }

    /// <summary>Reads the status until one of <paramref name="bits"/> is set.</summary>
    /// <returns>The status as last read, with none of them when the time passed.</returns>
    private uint WaitFor(uint bits, uint microseconds)
    {
        uint status = 0;
        for (uint waited = 0; waited <= microseconds; waited += StepMicroseconds)
        {
            status = _registers.Read32(StatusRegister);
            if ((status & bits) != 0)
            {
                return status;
            }

            _delay.Wait(StepMicroseconds);
        }

        return status;
    }

    /// <summary>Waits for <paramref name="bits"/> of a register to read 0.</summary>
    private bool Settles(uint register, uint bits, uint microseconds)
    {
        for (uint waited = 0; waited <= microseconds; waited += StepMicroseconds)
        {
            if ((_registers.Read32(register) & bits) == 0)
            {
                return true;
            }

            _delay.Wait(StepMicroseconds);
        }

        return false;
    }

    /// <summary>Waits for <paramref name="bits"/> of a register to all read 1.</summary>
    private bool Rises(uint register, uint bits, uint microseconds)
    {
        for (uint waited = 0; waited <= microseconds; waited += StepMicroseconds)
        {
            if ((_registers.Read32(register) & bits) == bits)
            {
                return true;
            }

            _delay.Wait(StepMicroseconds);
        }

        return false;
    }
}
