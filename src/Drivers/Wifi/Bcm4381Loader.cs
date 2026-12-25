using System;
using System.Collections.Generic;
using GlieseOS.Drivers.Sdio;

namespace GlieseOS.Drivers.Wifi;

/// <summary>
/// Puts the firmware into the watch's WiFi chip and starts it, in the steps the watch's own
/// kernel takes: find the chip's blocks, stop its processor, write the firmware at the start
/// of its memory and the board's settings at the end, start the processor, and turn on the
/// card's second function, which frames go through once the firmware runs.
/// <para>
/// The chip is the one <see cref="Bcm4381"/> read: its clock is forced on and the window on
/// its bus is at the bus's start.
/// </para>
/// </summary>
internal sealed class Bcm4381Loader
{
    /// <summary>The function frames go through, and the length of its blocks.</summary>
    public const uint FrameFunction = 2;
    public const uint FrameBlockLength = 256;

    /// <summary>The start of the chip's bus, where its common registers are.</summary>
    private const uint CommonRegisters = 0x18000000;

    /// <summary>Where the chip's memory starts, as its processor sees it.</summary>
    public const uint MemoryStart = 0x740000;

    /// <summary>The card's common registers: the functions that are on, the ones that are ready, and Broadcom's own, what the card is told it may do.</summary>
    private const uint FunctionEnable = 0x02;
    private const uint FunctionReady = 0x03;
    private const uint CardAbilities = 0xF0;
    private const byte FunctionOne = 0x02;
    private const byte FunctionTwo = 0x04;

    /// <summary>Among what the card is told it may do: answer a command without decoding it first.</summary>
    private const byte AnswersUndecoded = 0x08;

    /// <summary>Function 1's own registers, beside the window's.</summary>
    private const uint Watermark = 0x10008;
    private const uint DeviceControl = 0x10009;
    private const uint ClockRegister = 0x1000E;
    private const uint BusyControl = 0x1001D;
    private const uint WakeControl = 0x1001E;
    private const uint SleepControl = 0x1001F;

    /// <summary>The device control's bits: the card's lines cut off from the chip, and the watermark of function 2 in use.</summary>
    private const byte LinesIsolated = 0x08;
    private const byte WatermarkInUse = 0x10;

    /// <summary>The clock register: the fast clock forced, the slow and the fast one asked for, and whether each is there.</summary>
    private const byte ForceFastClock = 0x02;
    private const byte AskSlowClock = 0x08;
    private const byte AskFastClock = 0x10;
    private const byte SlowClockThere = 0x40;
    private const byte FastClockThere = 0x80;

    /// <summary>The busy control in use, the wake control's wait for the fast clock, and the bit that keeps the card's side of the chip awake.</summary>
    private const byte BusyControlInUse = 0x80;
    private const byte WaitForFastClock = 0x02;
    private const byte KeepAwake = 0x01;

    /// <summary>The revisions of the chip's SDIO block from which it has the sleep register, and the watermark and busy control.</summary>
    private const uint FirstWithSleepRegister = 12;
    private const uint FirstWithBusyControl = 15;

    /// <summary>The watermark an SDIO block older than that is given once frames go.</summary>
    private const byte OlderWatermark = 8;

    /// <summary>
    /// The chip's common registers: what it has (the power block is bit 28), and from
    /// revision 35 what else (bit 6: the power block has registers of its own).
    /// </summary>
    private const uint CommonAbilities = 0x04;
    private const uint MoreCommonAbilities = 0xAC;
    private const uint HasPowerBlock = 1u << 28;
    private const uint PowerBlockApart = 1u << 6;
    private const uint FirstWithMoreAbilities = 35;

    /// <summary>
    /// The power block's register on what the chip keeps through its sleep: with bits 26
    /// and 27 both clear, the chip can sleep and wake by itself.
    /// </summary>
    private const uint Retention = 0x670;
    private const uint RetentionOff = (1u << 26) | (1u << 27);

    /// <summary>The revision of the SDIO block whose settings must not start on the last word of a 64-byte block.</summary>
    private const uint RevisionWithSettingsFault = 7;
    private const uint FaultyOffsetBits = 0x3C;

    /// <summary>
    /// Two masks of the chip's power block, the resources it may turn on and the ones it
    /// keeps on, and its state. The watch's own kernel adds two resources to both masks
    /// before it loads this chip, at these addresses.
    /// </summary>
    private const uint MostResources = 0x1801261C;
    private const uint LeastResources = 0x18012618;
    private const uint ResourceState = 0x1801260C;
    private const uint AddedResources = (1u << 27) | (1u << 28);
    private const uint ResourceSettleMicroseconds = 120;

    /// <summary>A register the watch's own kernel writes 7 to, 16 bits wide, before it loads this chip.</summary>
    private const uint IndexRegister = 0x18010040;
    private const ushort IndexWritten = 0x7;

    /// <summary>The processor's registers: how many banks of memory it has (3:0 and 7:4), which one is asked about, and what it is.</summary>
    private const uint BankCounts = 0x04;
    private const uint BankIndex = 0x40;
    private const uint BankInfo = 0x44;
    private const uint BankCountBits = 0xF;
    private const int SecondBankCountShift = 4;
    private const uint BankSizeBits = 0x7F;
    private const uint BankInSmallUnits = 0x200;
    private const uint SmallUnit = 1024;
    private const uint LargeUnit = 8192;

    /// <summary>In the processor's control bits: held from running.</summary>
    private const uint Halted = 0x20;

    /// <summary>The SDIO block's registers: its control, what it signals, which signals reach the host, and the word given to the firmware.</summary>
    private const uint BusControl = 0x000;
    private const uint Signals = 0x020;
    private const uint SignalMask = 0x024;
    private const uint MailboxDataToChip = 0x048;
    private const uint ResetWithCard = 1u << 1;
    private const uint EverySignal = 0xFFFFFFFF;

    /// <summary>The signals the watch's own kernel asks for: the firmware's four, and the chip waking up.</summary>
    public const uint HostSignals = 0x000000F0 | ChipWoke;
    private const uint ChipWoke = 1u << 29;

    /// <summary>The version of the frame protocol, told to the firmware in bits 23:16 of the word it is given.</summary>
    public const uint ProtocolVersion = 4;
    private const int ProtocolVersionShift = 16;

    /// <summary>The firmware goes in pieces of this many bytes.</summary>
    private const int PieceLength = 2048;

    /// <summary>How much of the firmware is read back at its start and at its end, to see the memory kept it.</summary>
    private const int ProbeLength = 64;

    /// <summary>How many stages name entries of a table that made no sense, three entries each.</summary>
    private const int TableLinesSaid = 4;

    /// <summary>How long a clock is waited for, and function 2, and how often each is asked.</summary>
    private const uint ClockWaitMicroseconds = 1000000;
    private const uint ClockStepMicroseconds = 1000;
    private const uint FunctionWaitMicroseconds = 3000000;
    private const uint FunctionStepMicroseconds = 1000;

    private readonly SdioCard _card;
    private readonly BcmBackplane _bus;
    private readonly IDelay _delay;
    private readonly IDriverLog _log;
    private readonly bool _quiet;
    private readonly List<BcmCore> _cores = [];

    private BcmCore? _common;
    private BcmCore? _processor;
    private BcmCore? _sdio;
    private bool _halted;

    /// <param name="quiet">Set for a second try: what the chip's blocks read is not said again.</param>
    public Bcm4381Loader(SdioCard card, BcmBackplane bus, IDelay delay, IDriverLog log, bool quiet = false)
    {
        _card = card;
        _bus = bus;
        _delay = delay;
        _log = log;
        _quiet = quiet;
    }

    /// <summary>The blocks the chip's table holds.</summary>
    public IReadOnlyList<BcmCore> Cores => _cores;

    /// <summary>The chip's SDIO block, null before <see cref="Attach"/> found it.</summary>
    public BcmCore? SdioCore => _sdio;

    /// <summary>How much memory the chip's processor has, in bytes.</summary>
    public uint MemoryLength { get; private set; }

    /// <summary>The address of the last word of the chip's memory, which a firmware that runs replaces.</summary>
    public uint MemoryTop => MemoryStart + MemoryLength - 4;

    /// <summary>How long the firmware took to bring the fast clock, and function 2, in milliseconds.</summary>
    public uint ClockMilliseconds { get; private set; }

    public uint FunctionMilliseconds { get; private set; }

    /// <summary>Whether the chip can sleep and wake by itself, as its power block says once the firmware runs.</summary>
    public bool SleepsByItself { get; private set; }

    /// <summary>The signals the chip's SDIO block was last told to keep for the host.</summary>
    public uint SignalsAsked { get; private set; }

    /// <summary>Finds the chip's blocks, reads how much memory it has and sets it up for a firmware.</summary>
    /// <returns>Null once a firmware can be written, else the step that did not pass.</returns>
    public string? Attach()
    {
        Say("bcm: reading the chip's blocks");
        SdioStatus status = BcmEnumeration.Read(_bus, CommonRegisters, _cores, out uint table, out string? fault, out uint blockAt);
        if (status != SdioStatus.Done)
        {
            return $"the chip's table failed ({status}, at {table:X})";
        }

        if (fault is not null)
        {
            // What the table of the watch's chip holds is not known but from the chip: the
            // entries of the block the reading stopped in are said as they read.
            SayTable(blockAt);
            return $"the chip's table at {table:X}: {fault}";
        }

        _common = BcmEnumeration.Find(_cores, BcmCore.Common);
        _processor = BcmEnumeration.Find(_cores, BcmCore.Processor);
        _sdio = BcmEnumeration.Find(_cores, BcmCore.SdioDevice);
        Say($"bcm: table {table:X}, {_cores.Count} blocks");
        if (_processor is null || _sdio is null || _processor.Wrappers.Length == 0)
        {
            return $"the chip's table has no processor or bus ({_cores.Count})";
        }

        Say($"bcm: sd {_sdio.Registers:X} r{_sdio.Revision} cpu {_processor.Registers:X} r{_processor.Revision}");
        Say($"bcm: cpu wrapper {_processor.Wrappers[0]:X} x{_processor.Wrappers.Length}");

        // What the watch's own kernel does to this chip before anything else: two resources
        // added to what its power block may turn on, then to what it keeps on, and an index
        // register written. It checks none of it: a register that fails here is said, and
        // the start goes on.
        status = _bus.Read32(MostResources, out uint most);
        if (status == SdioStatus.Done)
        {
            status = _bus.Write32(MostResources, most | AddedResources);
        }

        _delay.Wait(ResourceSettleMicroseconds);
        uint least = 0;
        if (status == SdioStatus.Done)
        {
            status = _bus.Read32(LeastResources, out least);
        }

        if (status == SdioStatus.Done)
        {
            status = _bus.Write32(LeastResources, least | AddedResources);
        }

        _delay.Wait(ResourceSettleMicroseconds);
        uint state = 0;
        if (status == SdioStatus.Done)
        {
            status = _bus.Read32(ResourceState, out state);
        }

        if (status == SdioStatus.Done)
        {
            status = _bus.Write16(IndexRegister, IndexWritten);
        }

        if (status == SdioStatus.Done)
        {
            Say($"bcm: pmu {most:X} {least:X} > {state:X}");
        }
        else
        {
            _log.Stage($"bcm: pmu {most:X} {least:X} failed ({status})");
        }

        // The card's side of the chip is kept awake, and waits for the fast clock when woken.
        // Neither write is checked, as the watch's own kernel checks neither.
        if (_sdio.Revision >= FirstWithSleepRegister)
        {
            status = _card.ReadByte(BcmBackplane.Function, SleepControl, out byte sleep);
            if (status == SdioStatus.Done && (sleep & KeepAwake) == 0)
            {
                _card.WriteByte(BcmBackplane.Function, SleepControl, (byte)(sleep | KeepAwake));
            }
        }

        _card.ReadByte(BcmBackplane.Function, WakeControl, out _);
        _card.WriteByte(BcmBackplane.Function, WakeControl, WaitForFastClock);
        _card.ReadByte(BcmBackplane.Function, WakeControl, out _);

        string? failure = ReadMemoryLength();
        if (failure is not null)
        {
            return failure;
        }

        Say($"bcm: ram {MemoryStart:X} {MemoryLength:X}");

        // A reset of the card resets the chip's own bus too. Not checked by the watch's own
        // kernel either.
        status = _bus.Read32(_sdio.Registers + BusControl, out uint control);
        if (status == SdioStatus.Done)
        {
            status = _bus.Write32(_sdio.Registers + BusControl, control | ResetWithCard);
        }

        if (status != SdioStatus.Done)
        {
            _log.Stage($"bcm: bus control failed ({status})");
        }

        // Function 2 off, so that the chip forgets any frame it had begun; the chip's clock
        // let go; then the length of function 2's blocks and how full its queue gets before
        // the chip says so. None of these is checked by the watch's own kernel but the
        // block length.
        _card.WriteByte(0, FunctionEnable, FunctionOne);
        _card.WriteByte(BcmBackplane.Function, ClockRegister, 0);
        status = _card.SetBlockLength(FrameFunction, FrameBlockLength);
        if (status != SdioStatus.Done)
        {
            return $"function 2's block length failed ({status})";
        }

        if (_sdio.Revision >= FirstWithBusyControl)
        {
            byte quarter = (byte)(FrameBlockLength / 4);
            _card.WriteByte(BcmBackplane.Function, Watermark, quarter);
            if (_card.ReadByte(BcmBackplane.Function, DeviceControl, out byte device) == SdioStatus.Done)
            {
                _card.WriteByte(BcmBackplane.Function, DeviceControl, (byte)(device | WatermarkInUse));
            }

            _card.WriteByte(BcmBackplane.Function, BusyControl, (byte)(quarter | BusyControlInUse));
        }

        return null;
    }

    /// <summary>
    /// Says what decides whether the chip's memory can be written, for a firmware that did
    /// not go in: the processor's wrapper and the chip's clock, then what the memory makes of
    /// one word, written and read back. A memory that takes a word and not a block is the
    /// card's bus; one that takes neither is the chip. Nothing is asked of a processor that
    /// <see cref="Download"/> did not halt: its memory is out of reach while it is in reset.
    /// </summary>
    /// <param name="image">The firmware, whose first word is the one written.</param>
    public void SayMemory(byte[] image)
    {
        BcmCore? processor = _processor;
        if (processor is null || !_halted || image.Length < 4)
        {
            return;
        }

        SdioStatus status = processor.ReadWrapper(_bus, out uint control, out uint reset);
        _card.ReadByte(BcmBackplane.Function, ClockRegister, out byte clock);
        _log.Stage(status == SdioStatus.Done ? $"bcm: cpu {control:X} {reset:X} clock {clock:X}" : $"bcm: cpu not read ({status}) clock {clock:X}");

        Span<byte> back = stackalloc byte[4];
        SdioStatus written = _bus.WriteMemory(MemoryStart, image.AsSpan(0, 4));
        SdioStatus read = _bus.ReadMemory(MemoryStart, back);
        uint word = back[0] | ((uint)back[1] << 8) | ((uint)back[2] << 16) | ((uint)back[3] << 24);
        _log.Stage($"bcm: ram word {written}, back {read} {word:X}");
    }

    /// <summary>A line of what the chip's blocks read, which a second try does not say again.</summary>
    private void Say(string text)
    {
        if (!_quiet)
        {
            _log.Stage(text);
        }
    }

    /// <summary>Stops the chip's processor, writes the firmware and the settings, and starts the processor on them.</summary>
    /// <returns>Null once the processor was let go, else the step that did not pass.</returns>
    public string? Download(WifiFirmware firmware)
    {
        BcmCore? processor = _processor;
        BcmCore? sdio = _sdio;
        if (processor is null || sdio is null)
        {
            return "the chip's blocks were not read";
        }

        byte[] image = firmware.Image;
        byte[] settings = BcmSettings.Pack(firmware.Settings, out int settingCount);
        if (image.Length < 4)
        {
            return "the firmware holds nothing";
        }

        if (settings.Length == 0)
        {
            return "the settings file holds no setting";
        }

        // The pieces the firmware goes in must end before the memory does.
        uint pieces = ((uint)image.Length + PieceLength - 1) / PieceLength * PieceLength;
        if (pieces >= MemoryLength || (uint)settings.Length + 8 >= MemoryLength - pieces)
        {
            return $"the firmware does not fit ({image.Length:X} in {MemoryLength:X})";
        }

        // The slow clock is enough until the firmware runs. A clock that does not come is
        // said and not waited for further: the watch's own kernel goes on as well.
        if (!WaitForClock(AskSlowClock, fast: false, out byte clock, out _))
        {
            _log.Stage($"bcm: no slow clock ({clock:X})");
        }

        _log.Stage("bcm: halting the processor");
        SdioStatus status = processor.Reset(_bus, _delay, Halted, Halted, out _);
        if (status != SdioStatus.Done)
        {
            return $"the processor did not halt ({status})";
        }

        _halted = true;

        _log.Stage($"bcm: firmware, {image.Length} bytes");
        for (int at = 0; at < image.Length; at += PieceLength)
        {
            int length = Math.Min(PieceLength, image.Length - at);
            status = _bus.WriteMemory(MemoryStart + (uint)at, image.AsSpan(at, length));
            if (status != SdioStatus.Done)
            {
                return $"the firmware stopped at {at:X} ({status})";
            }
        }

        // Not something the watch's own kernel does: the two ends of the firmware are read
        // back, so that a memory that kept nothing is told apart from a firmware that
        // does not start.
        _log.Stage(ProbeImage(image));

        // The settings end one word under the top of the memory, and that word says how
        // long they are.
        uint top = MemoryTop;
        uint length32 = (uint)settings.Length;
        uint address = top - length32;
        if (sdio.Revision == RevisionWithSettingsFault && (address & FaultyOffsetBits) == FaultyOffsetBits && length32 > 4)
        {
            Array.Resize(ref settings, settings.Length + 4);
            length32 += 4;
            address -= 4;
        }

        _log.Stage($"bcm: {settingCount} settings at {address:X}");
        status = _bus.WriteMemory(address, settings);
        if (status != SdioStatus.Done)
        {
            _log.Stage($"bcm: settings not written ({status})");
        }

        // Read back as the watch's own kernel reads them, whether they were written or not:
        // settings that differ are said and the start goes on; settings that cannot be read
        // leave a length of 0.
        byte[] back = new byte[settings.Length];
        status = _bus.ReadMemory(address, back);
        uint token = BcmSettings.LengthToken(top - address);
        if (status != SdioStatus.Done)
        {
            _log.Stage($"bcm: settings not read back ({status})");
            token = 0;
        }
        else if (!back.AsSpan().SequenceEqual(settings))
        {
            _log.Stage("bcm: settings read back differ");
        }

        Span<byte> word = stackalloc byte[4];
        Store(word, token);
        status = _bus.WriteMemory(top, word);
        if (status != SdioStatus.Done)
        {
            return $"the settings' length was not written ({status})";
        }

        // What the SDIO block signalled so far is forgotten: a write the watch's own kernel
        // does not check, so one that fails is said and the start goes on.
        status = _bus.Write32(sdio.Registers + Signals, EverySignal);
        if (status != SdioStatus.Done)
        {
            _log.Stage($"bcm: signals not cleared ({status})");
        }

        // The first word of the firmware goes where the processor starts, and is read back.
        // The processor is let go even when that word could not be written or read, as the
        // watch's own kernel lets it go, and the start then stops.
        uint first = image[0] | ((uint)image[1] << 8) | ((uint)image[2] << 16) | ((uint)image[3] << 24);
        Store(word, first);
        SdioStatus start = _bus.WriteMemory(0, word);
        if (start == SdioStatus.Done)
        {
            word.Clear();
            start = _bus.ReadMemory(0, word);
            uint kept = word[0] | ((uint)word[1] << 8) | ((uint)word[2] << 16) | ((uint)word[3] << 24);
            if (start == SdioStatus.Done && kept != first)
            {
                return $"address 0 reads {kept:X}, not {first:X}";
            }
        }

        _log.Stage("bcm: starting the processor");
        status = processor.Reset(_bus, _delay, 0, 0, out _);
        if (status != SdioStatus.Done)
        {
            return $"the processor did not start ({status})";
        }

        if (start != SdioStatus.Done)
        {
            return $"address 0 was not written ({start})";
        }

        _card.WriteByte(BcmBackplane.Function, ClockRegister, 0);
        return null;
    }

    /// <summary>Waits for the firmware to bring the chip's fast clock, then turns function 2 on and waits for the firmware to say it is ready.</summary>
    /// <returns>Null once frames can go, else the step that did not pass.</returns>
    public string? StartBus()
    {
        BcmCore? sdio = _sdio;
        if (sdio is null)
        {
            return "the chip's blocks were not read";
        }

        // Only a firmware that runs brings the fast clock.
        if (!WaitForClock(AskFastClock, fast: true, out byte clock, out uint waited))
        {
            return $"no fast clock: the firmware does not start ({clock:X})";
        }

        ClockMilliseconds = waited / 1000;
        _log.Stage($"bcm: fast clock {clock:X} after {ClockMilliseconds} ms");

        // The clock is forced for as long as frames go, so that what the firmware signals
        // reaches the card.
        SdioStatus status = _card.ReadByte(BcmBackplane.Function, ClockRegister, out byte saved);
        if (status == SdioStatus.Done)
        {
            status = _card.WriteByte(BcmBackplane.Function, ClockRegister, (byte)(saved | ForceFastClock));
        }

        if (status != SdioStatus.Done)
        {
            return $"the fast clock was not forced ({status})";
        }

        _log.Stage("bcm: function 2");
        _bus.Write32(sdio.Registers + MailboxDataToChip, ProtocolVersion << ProtocolVersionShift);
        const byte both = FunctionOne | FunctionTwo;
        _card.WriteByte(0, FunctionEnable, both);
        byte ready = 0;
        waited = 0;
        while (waited <= FunctionWaitMicroseconds)
        {
            _card.ReadByte(0, FunctionReady, out ready);
            if (ready == both)
            {
                break;
            }

            _delay.Wait(FunctionStepMicroseconds);
            waited += FunctionStepMicroseconds;
        }

        if (ready != both)
        {
            // Function 2 is turned off again, and the clock put back as it was.
            _card.WriteByte(0, FunctionEnable, FunctionOne);
            _card.WriteByte(BcmBackplane.Function, ClockRegister, saved);
            return $"function 2 never ready ({ready:X})";
        }

        FunctionMilliseconds = waited / 1000;
        _log.Stage($"bcm: function 2 ready after {FunctionMilliseconds} ms");

        // The signals are read whether the chip keeps them for the host or not: a mask that
        // was not written is said, as the watch's own kernel does not stop on it either.
        SignalsAsked = HostSignals;
        status = _bus.Write32(sdio.Registers + SignalMask, SignalsAsked);
        if (status != SdioStatus.Done)
        {
            _log.Stage($"bcm: signals not asked for ({status})");
        }

        if (sdio.Revision < FirstWithBusyControl)
        {
            _card.WriteByte(BcmBackplane.Function, Watermark, OlderWatermark);
        }

        // A chip that sleeps and wakes by itself keeps its fast clock forced while the host
        // talks to it, and its waking up is no signal to the host; another one gets the
        // clock register back as it was. A power block that cannot be read is taken as one
        // that says the chip does not.
        status = ReadSleepsByItself(out uint retention);
        _log.Stage(status == SdioStatus.Done ? $"bcm: retention {retention:X}" : $"bcm: retention not read ({status})");
        if (!SleepsByItself)
        {
            _card.WriteByte(BcmBackplane.Function, ClockRegister, saved);
            return null;
        }

        _card.ReadByte(BcmBackplane.Function, WakeControl, out _);
        _card.WriteByte(BcmBackplane.Function, WakeControl, WaitForFastClock);
        _card.ReadByte(BcmBackplane.Function, WakeControl, out _);
        _card.WriteByte(0, CardAbilities, AnswersUndecoded);
        _card.WriteByte(BcmBackplane.Function, ClockRegister, ForceFastClock);
        SignalsAsked = HostSignals & ~ChipWoke;
        status = _bus.Write32(sdio.Registers + SignalMask, SignalsAsked);
        if (status != SdioStatus.Done)
        {
            _log.Stage($"bcm: signals not asked for ({status})");
        }

        return null;
    }

    /// <summary>Names the entries of the chip's table from an address on, three a stage.</summary>
    private void SayTable(uint at)
    {
        for (int line = 0; line < TableLinesSaid; line++)
        {
            SdioStatus status = _bus.Read32(at, out uint first);
            uint second = 0;
            uint third = 0;
            if (status == SdioStatus.Done)
            {
                status = _bus.Read32(at + 4, out second);
            }

            if (status == SdioStatus.Done)
            {
                status = _bus.Read32(at + 8, out third);
            }

            if (status != SdioStatus.Done)
            {
                return;
            }

            _log.Stage($"erom {at:X}: {first:X} {second:X} {third:X}");
            at += 12;
        }
    }

    /// <summary>Reads, in the chip's power block, whether the chip can sleep and wake by itself.</summary>
    private SdioStatus ReadSleepsByItself(out uint retention)
    {
        retention = 0;
        SdioStatus status = _bus.Read32(CommonRegisters + CommonAbilities, out uint abilities);
        if (status != SdioStatus.Done || (abilities & HasPowerBlock) == 0)
        {
            return status;
        }

        // The power block's registers are among the common ones, or in a block of their own.
        uint registers = CommonRegisters;
        BcmCore? power = BcmEnumeration.Find(_cores, BcmCore.Power);
        if (_common is not null && _common.Revision >= FirstWithMoreAbilities && power is not null)
        {
            status = _bus.Read32(CommonRegisters + MoreCommonAbilities, out uint more);
            if (status != SdioStatus.Done)
            {
                return status;
            }

            if ((more & PowerBlockApart) != 0)
            {
                registers = power.Registers;
            }
        }

        status = _bus.Read32(registers + Retention, out retention);
        SleepsByItself = status == SdioStatus.Done && (retention & RetentionOff) == 0;
        return status;
    }

    /// <summary>Asks for one of the chip's clocks and waits for the chip to say it is there.</summary>
    /// <param name="ask">What is written to the clock register.</param>
    /// <param name="fast">The fast clock is there when the chip says both are; the slow one, when it says either is.</param>
    private bool WaitForClock(byte ask, bool fast, out byte clock, out uint waited)
    {
        waited = 0;
        clock = 0;
        if (_card.WriteByte(BcmBackplane.Function, ClockRegister, ask) != SdioStatus.Done)
        {
            return false;
        }

        if (_card.ReadByte(BcmBackplane.Function, ClockRegister, out clock) != SdioStatus.Done)
        {
            return false;
        }

        while (!IsThere(clock, fast) && waited < ClockWaitMicroseconds)
        {
            _delay.Wait(ClockStepMicroseconds);
            waited += ClockStepMicroseconds;
            if (_card.ReadByte(BcmBackplane.Function, ClockRegister, out clock) != SdioStatus.Done)
            {
                return false;
            }
        }

        if (!IsThere(clock, fast))
        {
            return false;
        }

        // The card's lines are not cut off from the chip while its clock is asked for.
        if (_card.ReadByte(BcmBackplane.Function, DeviceControl, out byte device) == SdioStatus.Done && (device & LinesIsolated) != 0)
        {
            _card.WriteByte(BcmBackplane.Function, DeviceControl, (byte)(device & ~LinesIsolated));
        }

        return true;
    }

    private static bool IsThere(byte clock, bool fast)
    {
        const byte both = SlowClockThere | FastClockThere;
        return fast ? (clock & both) == both : (clock & both) != 0;
    }

    /// <summary>Adds up the banks of memory the chip's processor has, the processor being taken out of reset, held, to be asked.</summary>
    private string? ReadMemoryLength()
    {
        BcmCore processor = _processor!;
        SdioStatus status = processor.IsUp(_bus, out bool wasUp);
        if (status == SdioStatus.Done && !wasUp)
        {
            // A wrapper that reads as if nothing were there is left alone by the watch's
            // own kernel, which asks the processor all the same: so does this.
            status = processor.Reset(_bus, _delay, Halted, Halted, out bool reached);
            if (status == SdioStatus.Done && !reached)
            {
                _log.Stage($"bcm: nothing at the cpu wrapper {processor.Wrappers[0]:X}");
            }
        }

        uint counts = 0;
        if (status == SdioStatus.Done)
        {
            status = _bus.Read32(processor.Registers + BankCounts, out counts);
        }

        uint banks = (counts & BankCountBits) + ((counts >> SecondBankCountShift) & BankCountBits);
        uint length = 0;
        for (uint i = 0; i < banks && status == SdioStatus.Done; i++)
        {
            status = _bus.Write32(processor.Registers + BankIndex, i);
            uint info = 0;
            if (status == SdioStatus.Done)
            {
                status = _bus.Read32(processor.Registers + BankInfo, out info);
            }

            length += ((info & BankSizeBits) + 1) * ((info & BankInSmallUnits) != 0 ? SmallUnit : LargeUnit);
        }

        if (status == SdioStatus.Done && !wasUp)
        {
            status = processor.Disable(_bus, _delay, 0);
        }

        if (status != SdioStatus.Done)
        {
            return $"the processor's memory was not read ({status})";
        }

        MemoryLength = length;
        return length == 0 ? $"the processor says it has no memory ({counts:X})" : null;
    }

    /// <summary>Reads the first and the last bytes of the firmware back from the chip's memory.</summary>
    /// <returns>The line that says how they compare.</returns>
    private string ProbeImage(byte[] image)
    {
        int length = Math.Min(ProbeLength, image.Length & ~3);
        Span<byte> back = stackalloc byte[ProbeLength];
        back = back.Slice(0, length);
        SdioStatus status = _bus.ReadMemory(MemoryStart, back);
        if (status != SdioStatus.Done)
        {
            return $"bcm: firmware not read back ({status})";
        }

        if (!back.SequenceEqual(image.AsSpan(0, length)))
        {
            return $"bcm: firmware differs at its start ({back[0]:X2}{back[1]:X2})";
        }

        int last = (image.Length - length) & ~3;
        status = _bus.ReadMemory(MemoryStart + (uint)last, back);
        if (status != SdioStatus.Done)
        {
            return $"bcm: firmware not read back ({status})";
        }

        return back.SequenceEqual(image.AsSpan(last, length)) ? "bcm: firmware kept by the memory" : $"bcm: firmware differs at {last:X}";
    }

    private static void Store(Span<byte> word, uint value)
    {
        word[0] = (byte)value;
        word[1] = (byte)(value >> 8);
        word[2] = (byte)(value >> 16);
        word[3] = (byte)(value >> 24);
    }
}
