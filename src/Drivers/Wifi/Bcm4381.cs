using System;
using System.Collections.Generic;
using System.Text;
using GlieseOS.Drivers.Sdio;

namespace GlieseOS.Drivers.Wifi;

/// <summary>
/// The watch's WiFi chip, a Broadcom (now Synaptics) 4381: reached through function 1 of its
/// SDIO card, which is a window on the chip's own bus, asked what it is, then given its
/// firmware, which is asked in turn what it is and which address it has, then to look
/// for networks, and to join the one the watch was told.
/// <para>
/// The chip keeps its clock off until asked: its registers are read once it says the clock
/// is there. Its first register, at the start of that bus, holds its number.
/// </para>
/// <para>
/// The chip has no firmware of its own: its processor runs what the host writes into its
/// memory each time it is turned on (<see cref="Bcm4381Loader"/>). Once the firmware runs,
/// it is talked to in frames (<see cref="BcmFrames"/>) that carry questions and orders
/// (<see cref="BcmControl"/>), and it looks for networks and joins one when told to
/// (<see cref="BcmStation"/>).
/// </para>
/// </summary>
internal sealed class Bcm4381
{
    /// <summary>The maker every card of this family names.</summary>
    public const ushort Vendor = 0x02D0;

    /// <summary>The number the chip reads of itself.</summary>
    public const uint Number = 0x4381;

    /// <summary>The function that reaches the chip's own bus, and the length of the blocks it is given.</summary>
    private const uint BusFunction = BcmBackplane.Function;
    private const uint BusBlockLength = 64;

    /// <summary>The chip's clock: what is asked of it, and what it says is there.</summary>
    private const uint ClockRegister = 0x1000E;
    private const byte ForceSlowClock = 0x01;
    private const byte AskSlowClock = 0x08;
    private const byte NoClockRequests = 0x20;
    private const byte SlowClockThere = 0x40;
    private const byte FastClockThere = 0x80;
    private const byte ClockThere = SlowClockThere | FastClockThere;

    /// <summary>The chip's own pull-ups on the card's lines, turned off: the SoC's pins have theirs.</summary>
    private const uint PullUpRegister = 0x1000F;

    /// <summary>The start of the chip's bus, where its first register says what it is.</summary>
    private const uint FirstRegister = 0x18000000;
    private const uint NumberBits = 0xFFFF;
    private const int RevisionShift = 16;
    private const int PackageShift = 20;
    private const uint NibbleBits = 0xF;

    /// <summary>How long the chip is given to start its clock, how often it is asked, and the time the clock then takes.</summary>
    private const uint ClockWaitMicroseconds = 1500000;
    private const uint ClockStepMicroseconds = 1000;
    private const uint ClockSettleMicroseconds = 65;

    /// <summary>The length of the buffer a question to the firmware is asked in.</summary>
    private const int AnswerLength = 256;

    /// <summary>The length of an address on a network.</summary>
    private const int AddressLength = 6;

    /// <summary>
    /// The regulatory table goes to the firmware in pieces of this many bytes, each after
    /// twelve bytes that say what it is: flags (the first piece, the last one, and the
    /// version of this way of loading in 15:12), the kind of table, the piece's length, and
    /// a checksum that is not used. The whole is filled up to a multiple of eight.
    /// </summary>
    private const int TablePieceLength = 1408;
    private const int TableHeaderLength = 12;
    private const ushort FirstPiece = 0x0002;
    private const ushort LastPiece = 0x0004;
    private const ushort LoaderVersion = 1 << 12;
    private const ushort RegulatoryKind = 2;
    private const int TableMultiple = 8;

    /// <summary>How many of the last lines of the firmware's console are named when it does not start.</summary>
    private const int ConsoleLines = 4;

    private readonly SdioCard _card;
    private readonly IDelay _delay;
    private readonly IDriverLog _log;
    private readonly BcmBackplane _bus;
    private readonly Func<long>? _clock;

    private BcmConsole? _console;

    /// <param name="clock">A count that goes on by itself, for what a join draws; null where there is none.</param>
    public Bcm4381(SdioCard card, IDelay delay, IDriverLog log, Func<long>? clock = null)
    {
        _card = card;
        _delay = delay;
        _log = log;
        _bus = new BcmBackplane(card);
        _clock = clock;
    }

    /// <summary>The chip's first register as it read, 0 before <see cref="Start"/>.</summary>
    public uint Identity { get; private set; }

    /// <summary>The chip's number, its revision and its package, from that register.</summary>
    public uint ChipNumber => Identity & NumberBits;

    public uint Revision => (Identity >> RevisionShift) & NibbleBits;

    public uint Package => (Identity >> PackageShift) & NibbleBits;

    /// <summary>What the chip's clock register read once its clock was there.</summary>
    public byte ClockState { get; private set; }

    /// <summary>Whether the chip's firmware runs and answered.</summary>
    public bool FirmwareRuns { get; private set; }

    /// <summary>Why the firmware does not run, null when it does or was not tried.</summary>
    public string? FirmwareFailure { get; private set; }

    /// <summary>What the firmware says it is: the whole line, and the version in it.</summary>
    public string FirmwareLine { get; private set; } = string.Empty;

    public string FirmwareVersion { get; private set; } = string.Empty;

    /// <summary>The number the firmware keeps of itself in the chip's memory.</summary>
    public uint FirmwareNumber { get; private set; }

    /// <summary>The address the firmware has on a network, six bytes; all zero before it said.</summary>
    public byte[] Address { get; } = new byte[AddressLength];

    /// <summary>What the firmware says of its regulatory table once it was given one; empty before.</summary>
    public string RegulatoryVersion { get; private set; } = string.Empty;

    /// <summary>What loaded the firmware, for what it read of the chip; null before <see cref="StartFirmware"/>.</summary>
    public Bcm4381Loader? Loader { get; private set; }

    /// <summary>The frames exchanged with the firmware; null before it ran.</summary>
    public BcmFrames? Frames { get; private set; }

    /// <summary>The chip as a station, which looks for networks; null before its firmware answered.</summary>
    public BcmStation? Station { get; private set; }

    /// <summary>Why the firmware's radio did not come up or its scan did not end, null when both did or neither was tried.</summary>
    public string? RadioFailure { get; private set; }

    /// <summary>Why the network the watch was told is not joined, null when it is or when none was tried.</summary>
    public string? JoinFailure { get; private set; }

    /// <summary>The address as it is written: six bytes in hexadecimal, colons between.</summary>
    public string AddressText => $"{Address[0]:X2}:{Address[1]:X2}:{Address[2]:X2}:{Address[3]:X2}:{Address[4]:X2}:{Address[5]:X2}";

    /// <summary>Reaches the chip and reads what it is.</summary>
    /// <returns>Null when it is the watch's chip, else the step that did not pass.</returns>
    public string? Start()
    {
        // The watch's own kernel sets the function's block length before it turns it on.
        _log.Stage("bcm: function 1");
        SdioStatus status = _card.SetBlockLength(BusFunction, BusBlockLength);
        if (status != SdioStatus.Done)
        {
            return $"function 1's block length failed ({status})";
        }

        string? failure = _card.EnableFunction(BusFunction);
        if (failure is not null)
        {
            return failure;
        }

        // The clock is asked for with the chip's own requests held off, as the watch's own
        // kernel does before it reads anything of the chip.
        _log.Stage("bcm: clock");
        const byte asked = NoClockRequests | AskSlowClock;
        status = _card.WriteByte(BusFunction, ClockRegister, asked);
        byte clock = 0;
        if (status == SdioStatus.Done)
        {
            status = _card.ReadByte(BusFunction, ClockRegister, out clock);
        }

        if (status != SdioStatus.Done)
        {
            return $"the chip's clock register failed ({status})";
        }

        if ((clock & ~ClockThere) != asked)
        {
            return $"the chip's clock register reads {clock:X}";
        }

        for (uint waited = 0; (clock & ClockThere) == 0 && waited <= ClockWaitMicroseconds; waited += ClockStepMicroseconds)
        {
            _delay.Wait(ClockStepMicroseconds);
            status = _card.ReadByte(BusFunction, ClockRegister, out clock);
            if (status != SdioStatus.Done)
            {
                return $"the chip's clock register failed ({status})";
            }
        }

        if ((clock & ClockThere) == 0)
        {
            return $"the chip's clock never starts ({clock:X})";
        }

        ClockState = clock;
        status = _card.WriteByte(BusFunction, ClockRegister, NoClockRequests | ForceSlowClock);
        _delay.Wait(ClockSettleMicroseconds);
        if (status == SdioStatus.Done)
        {
            status = _card.WriteByte(BusFunction, PullUpRegister, 0);
        }

        if (status != SdioStatus.Done)
        {
            return $"the chip's clock did not take ({status})";
        }

        _log.Stage($"bcm: clock {clock:X}, reading");
        status = _bus.Read32(FirstRegister, out uint identity);
        if (status != SdioStatus.Done)
        {
            return $"the chip's first register failed ({status})";
        }

        Identity = identity;
        _log.Stage($"bcm: chip {identity:X}");
        return ChipNumber == Number ? null : $"not the watch's chip ({identity:X})";
    }

    /// <summary>
    /// Gives the chip its firmware, starts it, and asks it its address and what it is.
    /// <see cref="Start"/> returned null before. What stops it is kept in
    /// <see cref="FirmwareFailure"/> too.
    /// </summary>
    /// <returns>Null once the firmware answered, else the step that did not pass.</returns>
    public string? StartFirmware(WifiFirmware firmware)
    {
        string? failure = LoadAndAsk(firmware);
        FirmwareFailure = failure;
        FirmwareRuns = failure is null;
        return failure;
    }

    private string? LoadAndAsk(WifiFirmware firmware)
    {
        if (firmware.Image.Length < 4)
        {
            return "no firmware in this build";
        }

        // What decides how many bytes a command moves: the card's word on blocks, and each
        // function's longest.
        _log.Stage("sdio: reading the card's limits");
        SdioStatus status = _card.ReadLimits(BusFunction);
        if (status == SdioStatus.Done)
        {
            status = _card.ReadLimits(Bcm4381Loader.FrameFunction);
        }

        if (status != SdioStatus.Done)
        {
            return $"the card's limits failed ({status})";
        }

        _log.Stage($"sdio: caps {_card.Capabilities:X} blocks {_card.LongestBlockOf(BusFunction)} {_card.LongestBlockOf(Bcm4381Loader.FrameFunction)}");

        string? failure = GoFaster(out bool fast);
        if (failure is not null)
        {
            return failure;
        }

        // A command lost, whether it stopped the start or was only said on the way to a
        // firmware that then did not come up: what the controller read of it is said, the
        // command the card may still be in is stopped, and the whole is done again with
        // less asked of the bus. First one block a command, at the same speed; then at the
        // speed the card was found at.
        int lost = _card.FailureCount;
        Bcm4381Loader loader = new(_card, _bus, _delay, _log);
        Loader = loader;
        failure = Bring(loader, firmware, out bool written);
        while (failure is not null && _card.FailureCount != lost && (_card.MovesBlocks || fast))
        {
            _log.Stage($"bcm: {failure}");
            _log.Stage(_card.LastLoss);
            _card.Abort(BusFunction);
            if (_card.MovesBlocks)
            {
                _card.OneBlockACommand = true;
                _log.Stage("sdio: one block a command");
            }
            else
            {
                fast = false;
                string? slower = _card.SetSpeed(fast: false);
                if (slower is not null)
                {
                    return slower;
                }
            }

            // What the chip's blocks read is said once: again only when it was not said to its end.
            lost = _card.FailureCount;
            loader = new Bcm4381Loader(_card, _bus, _delay, _log, quiet: loader.MemoryLength != 0);
            Loader = loader;
            failure = Bring(loader, firmware, out written);
        }

        BcmConsole console = new(_bus, loader.MemoryTop);
        _console = console;
        if (failure is not null)
        {
            // What a firmware that was written left in memory says how far it got; for one
            // that did not go in with a command lost, what the last command and the memory say.
            if (written)
            {
                Explain(console, null);
            }
            else if (_card.FailureCount != lost)
            {
                _log.Stage(_card.LastLoss);
                loader.SayMemory(firmware.Image);
            }

            return failure;
        }

        BcmFrames frames = new(_card, _bus, loader.SdioCore!.Registers, loader.SignalsAsked);
        Frames = frames;
        BcmControl control = new(frames, _delay);

        _log.Stage("bcm: asking the firmware");
        byte[] answer = new byte[AnswerLength];
        failure = control.Get("cur_etheraddr", answer);
        if (failure is not null)
        {
            Explain(console, frames);
            return failure;
        }

        Array.Copy(answer, Address, AddressLength);
        _log.Stage($"bcm: mac {AddressText}");

        // A firmware that does not say what it is still runs: the watch's own kernel goes
        // on without its version too.
        Array.Clear(answer);
        failure = control.Get("ver", answer);
        if (failure is null)
        {
            FirmwareLine = FirstLine(answer);
            FirmwareVersion = VersionIn(FirmwareLine);
            _log.Stage($"fw: {FirmwareLine}");
        }
        else
        {
            _log.Stage($"fw: {failure}");
        }

        // The number the firmware keeps of itself in memory is the one its file is named by.
        if (console.Read([], 0) == SdioStatus.Done && console.FirmwareRan)
        {
            FirmwareNumber = console.FirmwareNumber;
            _log.Stage($"fw: id {console.FirmwareNumber:X} flags {console.Flags:X}");
        }

        // The regulatory table is not what makes the firmware run: one that is refused is
        // said, and the firmware is still up.
        if (firmware.Regulatory.Length > 0)
        {
            string? refused = LoadRegulatory(control, firmware.Regulatory, answer);
            _log.Stage(refused is null ? $"clm: {RegulatoryVersion}" : $"clm: {refused}");
        }

        _log.Stage($"bcm: frames {frames.Sent} out {frames.Read} in {frames.Bad} bad");
        Station = new BcmStation(frames, control, _delay, _log, _clock);
        return null;
    }

    /// <summary>
    /// Brings the firmware's radio up and looks once for the networks around.
    /// <see cref="StartFirmware"/> returned null before. What stops it is kept in
    /// <see cref="RadioFailure"/> too, and the networks found are the station's.
    /// </summary>
    /// <returns>Null once a scan ended by itself, else the step that did not pass.</returns>
    public string? LookForNetworks()
    {
        BcmStation? station = Station;
        if (station is null)
        {
            return "no firmware running";
        }

        string? failure = station.Start() ?? station.Scan();
        RadioFailure = failure;
        if (failure is not null && _console is not null)
        {
            Explain(_console, Frames);
        }

        return failure;
    }

    /// <summary>
    /// Looks for the networks around again. <see cref="LookForNetworks"/> brought the radio up
    /// before. A station that is on a network stays on it (<see cref="BcmStation.Scan"/>).
    /// </summary>
    /// <param name="taker">Whom the network's packets are for, null when the station is on none.</param>
    /// <param name="between">Called after each look at the chip, null for nothing.</param>
    /// <returns>Null once the scan ended by itself, else what stopped it.</returns>
    public string? LookAgain(PacketTaker? taker, Action? between)
    {
        RadioFailure = Station is null ? "no firmware running" : Station.Scan(taker, between);
        return RadioFailure;
    }

    /// <summary>Leaves the network the station is on (<see cref="BcmStation.LeaveNetwork"/>).</summary>
    public void Leave()
    {
        Station?.LeaveNetwork();
        JoinFailure = null;
    }

    /// <summary>
    /// Joins the network the watch was told, on an access point the scan heard.
    /// <see cref="LookForNetworks"/> returned null before. What stops it is kept in
    /// <see cref="JoinFailure"/> too.
    /// </summary>
    /// <returns>Null once the station is on the network, else why it is not.</returns>
    public string? Join(WifiKnownNetwork known)
    {
        BcmStation? station = Station;
        if (station is null)
        {
            return "no firmware running";
        }

        string? failure = station.Join(known, Address);
        JoinFailure = failure;

        // A firmware that was asked and did not get there may have said why on its console.
        if (failure is not null && _console is not null && station.JoinStep >= WifiJoinStep.Refused)
        {
            Explain(_console, Frames);
        }

        return failure;
    }

    /// <summary>One pass over the network the station is on (<see cref="BcmStation.Serve"/>). What ends it is kept in <see cref="JoinFailure"/> too.</summary>
    /// <param name="taker">Whom the network's packets are for.</param>
    /// <returns>Null while the station is on the network, else what ended it.</returns>
    public string? Serve(PacketTaker taker)
    {
        BcmStation? station = Station;
        if (station is null)
        {
            return "no firmware running";
        }

        JoinFailure = station.Serve(taker);
        return JoinFailure;
    }

    /// <summary>Reads the chip's blocks, writes the firmware, starts it and waits for it to be ready for frames.</summary>
    /// <param name="written">Whether the firmware was written and the processor started on it.</param>
    private static string? Bring(Bcm4381Loader loader, WifiFirmware firmware, out bool written)
    {
        written = false;
        string? failure = loader.Attach() ?? loader.Download(firmware);
        if (failure is not null)
        {
            return failure;
        }

        written = true;
        return loader.StartBus();
    }

    /// <summary>
    /// Takes the card's clock to 19.2 MHz and reads the chip's first register again; a chip
    /// that does not read the same there is taken back to 400 kHz.
    /// </summary>
    /// <param name="fast">Whether the card is left at 19.2 MHz.</param>
    private string? GoFaster(out bool fast)
    {
        fast = false;
        string? failure = _card.SetSpeed(fast: true);
        if (failure is not null)
        {
            return failure;
        }

        SdioStatus status = _bus.Read32(FirstRegister, out uint again);
        if (status == SdioStatus.Done && again == Identity)
        {
            fast = true;
            return null;
        }

        _log.Stage($"bcm: at 19.2 MHz {status} {again:X}, back");
        failure = _card.SetSpeed(fast: false);
        if (failure is not null)
        {
            return failure;
        }

        status = _bus.Read32(FirstRegister, out again);
        return status == SdioStatus.Done && again == Identity ? null : $"the chip is lost after a change of speed ({status} {again:X})";
    }

    /// <summary>Gives the firmware its regulatory table, a piece a message, and asks it what it made of it.</summary>
    /// <param name="answer">A buffer for the firmware's answer.</param>
    /// <returns>Null once the firmware took all of it, else what did not pass.</returns>
    private string? LoadRegulatory(BcmControl control, byte[] table, byte[] answer)
    {
        _log.Stage($"clm: {table.Length} bytes");
        for (int at = 0; at < table.Length; at += TablePieceLength)
        {
            int length = Math.Min(TablePieceLength, table.Length - at);
            int flags = LoaderVersion | (at == 0 ? FirstPiece : 0) | (at + length == table.Length ? LastPiece : 0);
            int whole = (TableHeaderLength + length + TableMultiple - 1) / TableMultiple * TableMultiple;
            byte[] piece = new byte[whole];
            piece[0] = (byte)flags;
            piece[1] = (byte)(flags >> 8);
            piece[2] = (byte)RegulatoryKind;
            piece[3] = RegulatoryKind >> 8;
            piece[4] = (byte)length;
            piece[5] = (byte)(length >> 8);
            piece[6] = (byte)(length >> 16);
            piece[7] = (byte)(length >> 24);
            Array.Copy(table, at, piece, TableHeaderLength, length);
            string? failure = control.Set("clmload", piece);
            if (failure is not null)
            {
                return $"at {at}: {failure}";
            }
        }

        Array.Clear(answer);
        string? unread = control.Get("clmver", answer);
        if (unread is not null)
        {
            return unread;
        }

        RegulatoryVersion = FirstLine(answer);
        return null;
    }

    /// <summary>Says what the chip's memory and the frames tell of a firmware that did not start or stopped answering.</summary>
    private void Explain(BcmConsole console, BcmFrames? frames)
    {
        if (frames is not null)
        {
            string loss = frames.Bad == 0 ? string.Empty : $" ({frames.LastLoss})";
            _log.Stage($"bcm: frames {frames.Sent} out {frames.Read} in {frames.Bad} bad{loss}");
            _log.Stage($"bcm: signals {frames.SignalsSeen:X} words {frames.MailboxWords:X} lost {frames.RegisterFailures}");
        }

        List<string> lines = [];
        SdioStatus status = console.Read(lines, ConsoleLines);
        if (status != SdioStatus.Done)
        {
            _log.Stage($"fw: memory not read ({status})");
            return;
        }

        if (!console.FirmwareRan)
        {
            _log.Stage($"fw: never ran, top {console.TopWord:X}");
            return;
        }

        string how = (console.Flags & BcmConsole.Trapped) != 0 ? "fault" : (console.Flags & BcmConsole.Asserted) != 0 ? "check" : "ran";
        _log.Stage($"fw: {how}, flags {console.Flags:X} id {console.FirmwareNumber:X}");
        for (int i = 0; i < lines.Count; i++)
        {
            _log.Stage($"fw> {lines[i]}");
        }
    }

    /// <summary>The text an answer starts with, up to its first line end or zero, without what a panel cannot show.</summary>
    private static string FirstLine(byte[] answer)
    {
        StringBuilder line = new();
        for (int i = 0; i < answer.Length && answer[i] != 0 && answer[i] != (byte)'\n'; i++)
        {
            char c = (char)answer[i];
            if (c >= ' ' && c < 0x7F)
            {
                line.Append(c);
            }
        }

        return line.ToString().Trim();
    }

    /// <summary>The word after "version" in what the firmware says it is; the whole line when it has none.</summary>
    private static string VersionIn(string line)
    {
        const string marker = "version ";
        int at = line.IndexOf(marker, StringComparison.Ordinal);
        if (at < 0)
        {
            return line;
        }

        at += marker.Length;
        int end = line.IndexOf(' ', at);
        return end < 0 ? line.Substring(at) : line.Substring(at, end - at);
    }
}
