using System;
using System.Collections.Generic;
using System.Text;

namespace GlieseOS.Drivers.Bench;

/// <summary>
/// A model of the firmware the WiFi chip runs, as far as its host sees it: whether it starts
/// from what the host left in the chip's memory, the fast clock and the second function it
/// then brings, the words and the console it leaves in memory, the frames it takes and
/// gives through function 2, which carry the host's questions and its answers, and the
/// events it sends of itself: the networks a scan finds among those its radio is told it
/// hears (<see cref="ModelNetwork"/>).
/// <para>
/// It is not the firmware: it runs no code of it. It starts when the memory holds what a
/// firmware needs to (the word at address 0 that the memory starts with, and settings under
/// a length that checks), and answers the few questions the drivers ask, from the settings
/// it found.
/// </para>
/// </summary>
internal sealed class WifiFirmwareModel
{
    /// <summary>The number the model's firmware keeps of itself, and what it says it is.</summary>
    public const uint Number = 0xB0B0CAFE;
    public const string Version = "20.27.1.1";
    public const string VersionLine = "wl0: Dec 25 2026 00:00:00 version 20.27.1.1 (bench) FWID 01-b0b0cafe";

    private const int HeaderLength = 12;
    private const int ControlHeaderLength = 16;
    private const uint BringUp = 2;
    private const uint GetVariable = 262;
    private const uint SetVariable = 263;
    private const uint FailedFlag = 0x01;
    private const int NotSupported = -23;
    private const int BadArgument = -2;
    private const int NotUp = -4;
    private const int Busy = -16;

    /// <summary>The events: how many there are, the one of a scan, and how one says a scan goes on, is over or was given up.</summary>
    private const int EventCount = 209;
    private const int MaskLength = (EventCount + 7) / 8;
    private const uint ScanResult = 69;
    private const uint InterfaceEvent = 54;
    private const uint Success = 0;
    private const uint Aborted = 4;
    private const uint Partial = 8;

    /// <summary>The frames an event or a network's packet comes in, and one of a kind no driver reads.</summary>
    private const int EventKind = 1;
    private const int DataKind = 2;
    private const int GroupKind = 3;

    /// <summary>The length of a network in a scan's result before its elements, and of what the newest layout adds to it.</summary>
    private const int NetworkLength = 132;
    private const int NewestExtra = 36;

    private const uint FramesWait = 1u << 6;
    private const uint WordLeft = 1u << 7;
    private const uint ChipWoke = 1u << 29;
    private const uint HostAcknowledged = 1u << 1;
    private const uint SendAgain = 1u << 0;
    private const uint AgainReady = 0x01;
    private const uint FirmwareReady = 0x08;
    private const uint FirmwareStopped = 0x10;
    private const uint ProtocolVersion = 4;

    /// <summary>The frames a host sends before the firmware has said how many it takes.</summary>
    private const byte TakenAtStart = 4;

    private const uint SharedVersion = 1;
    private const uint Trapped = 0x400;

    private const ushort FirstPiece = 0x0002;
    private const ushort LastPiece = 0x0004;
    private const ushort LoaderVersionBits = 0xF000;
    private const ushort LoaderVersion = 0x1000;

    private readonly BenchLedger _ledger;
    private readonly WifiChipBusModel _bus;
    private readonly List<byte[]> _toHost = [];
    private readonly List<string> _console = [];
    private readonly List<byte[]> _scan = [];
    private readonly byte[] _mask = new byte[MaskLength];

    private byte[]? _writing;
    private byte[]? _reading;
    private int _readAt;
    private byte[]? _lastGiven;
    private byte[]? _lastReply;
    private byte[]? _held;
    private bool _readSinceEnd;
    private byte _hostCount;
    private byte _ownCount;
    private byte _granted = TakenAtStart;
    private bool _tableBegun;
    private int _readyReads;
    private int _scanReads;

    public WifiFirmwareModel(BenchLedger ledger, WifiChipBusModel bus)
    {
        _ledger = ledger;
        _bus = bus;
    }

    /// <summary>Whether the firmware runs.</summary>
    public bool Runs { get; private set; }

    /// <summary>Why it did not start the last time the processor was let go; null when it did.</summary>
    public string? WhyNot { get; private set; }

    /// <summary>The settings the firmware found in memory, "name=value" each.</summary>
    public List<string> Settings { get; } = [];

    /// <summary>The address it has on a network: the one of its settings, else Broadcom's own.</summary>
    public byte[] Address { get; private set; } = [0x00, 0x90, 0x4C, 0x00, 0x00, 0x01];

    /// <summary>A firmware that does not start whatever the memory holds, one that stops on a fault once started, and one that never brings function 2.</summary>
    public bool NeverStarts { get; set; }

    public bool Faults { get; set; }

    public bool NeverReadiesFunctionTwo { get; set; }

    /// <summary>How many times function 2 reads not ready before it is.</summary>
    public int ReadyReadsBeforeReady { get; set; } = 2;

    /// <summary>How many frames ahead of the host's count it takes, and a firmware that answers nothing.</summary>
    public byte Window { get; set; } = 8;

    public bool AnswersNothing { get; set; }

    /// <summary>
    /// A firmware that gives its last answer once more when it is asked the next question,
    /// and the answer to that one only once the host has found the queue empty: what a host
    /// sees of an answer that came late.
    /// </summary>
    public bool RepeatsLastAnswer { get; set; }

    /// <summary>How many of the next frames it gives go out with a length that does not check.</summary>
    public int FramesToSpoil { get; set; }

    /// <summary>Where what a frame carries starts in the frames it gives: 12, or further.</summary>
    public int AnswerOffset { get; set; } = HeaderLength;

    /// <summary>An event it sends before its first answer, of this many bytes; 0 for none.</summary>
    public int EventBefore { get; set; }

    /// <summary>The regulatory table it was given, whole once its last piece came; what it says of it; and a firmware that refuses it.</summary>
    public List<byte> Regulatory { get; } = [];

    public bool RegulatoryComplete { get; private set; }

    public bool RefusesRegulatory { get; set; }

    /// <summary>A firmware that does not answer when asked what it is.</summary>
    public bool KnowsNoVersion { get; set; }

    /// <summary>Whether its radio was brought up.</summary>
    public bool IsUp { get; private set; }

    /// <summary>The networks its radio hears, in the order a scan reports them.</summary>
    public List<ModelNetwork> Air { get; } = ModelNetwork.Around();

    /// <summary>The layout of a scan's order it takes: 3 or 2, or 0 for the first one, which it then says nothing about.</summary>
    public int ScanVersion { get; set; } = 3;

    /// <summary>What it says it can do.</summary>
    public string Capabilities { get; set; } = "ap sta wme 802.11d 802.11h dualband ampdu p2p mchan sae mfp okc scanmac";

    /// <summary>How many times the host asks what is signalled before the next result of a scan is there.</summary>
    public int ReadsBetweenResults { get; set; } = 3;

    /// <summary>A firmware that refuses a scan, one whose scan never ends, and one that gives its scan up after this many results (-1 for never).</summary>
    public bool RefusesScan { get; set; }

    public bool NeverEndsScan { get; set; }

    public int AbortsScanAfter { get; set; } = -1;

    /// <summary>The version of a network in its results: 109, or 114, which is longer.</summary>
    public int NetworkVersion { get; set; } = 109;

    /// <summary>How many words of four bytes it puts before the packet of an event.</summary>
    public int WordsBeforePacket { get; set; }

    /// <summary>A firmware that sends its events in frames of the data kind.</summary>
    public bool EventsAsData { get; set; }

    /// <summary>How many of the next events go out with a length that does not check, and how many results with another scan's number.</summary>
    public int EventsToSpoil { get; set; }

    public int ResultsOfAnotherScan { get; set; }

    /// <summary>What it sends between two results of a scan besides them: an event of another kind, a packet of the network's, a frame of a kind no driver reads.</summary>
    public bool SendsOtherThings { get; set; }

    /// <summary>The scans it was asked for and the number the last one came with, the events it gave, and the mask of events the host left it.</summary>
    public int ScansAsked { get; private set; }

    public ushort LastScanNumber { get; private set; }

    public int EventsGiven { get; private set; }

    public byte[] EventMask => _mask;

    /// <summary>The frames taken from the host and given to it, the ones asked for again, and the questions asked by name.</summary>
    public int FramesTaken { get; private set; }

    public int FramesGiven { get; private set; }

    public int FramesAskedAgain { get; private set; }

    /// <summary>How many times the host ended a frame it was writing.</summary>
    public int WritesEnded { get; private set; }

    public List<string> Questions { get; } = [];

    /// <summary>Whether a frame waits for the host, whole or in part.</summary>
    public bool FrameWaits => _reading is not null || _toHost.Count > 0;

    /// <summary>What is left to read of the frame the host is in the middle of.</summary>
    public int LeftOfFrame => _reading is null ? 0 : _reading.Length - _readAt;

    /// <summary>The processor was halted or the chip lost its power: nothing runs.</summary>
    public void Stop()
    {
        Runs = false;
        _toHost.Clear();
        _writing = null;
        _reading = null;
        _lastGiven = null;
        _lastReply = null;
        _held = null;
        _readSinceEnd = false;
        _hostCount = 0;
        _ownCount = 0;
        _granted = TakenAtStart;
        _tableBegun = false;
        _readyReads = 0;
        Regulatory.Clear();
        RegulatoryComplete = false;
        IsUp = false;
        _scan.Clear();
        _scanReads = 0;
        Array.Clear(_mask);
    }

    /// <summary>The host asked what is signalled: time passes, and a scan that runs reports its next network when it is due.</summary>
    public void SignalsRead()
    {
        if (!Runs || _scan.Count == 0 || _toHost.Count > 0 || _reading is not null)
        {
            return;
        }

        if (++_scanReads < ReadsBetweenResults)
        {
            return;
        }

        _scanReads = 0;
        byte[] next = _scan[0];
        _scan.RemoveAt(0);
        if (SendsOtherThings)
        {
            // None of these is a result: an event of another kind when the host asked for it, a packet of the network's, a frame of a kind no driver reads.
            GiveEvent(InterfaceEvent, Success, new byte[8]);
            Give(DataKind, Packet(0x0806, new byte[28]));
            Give(GroupKind, new byte[16]);
        }

        GiveEvent(ScanResult, next.Length == 0 ? Aborted : next[0] == 0 ? Success : Partial, next.Length == 0 ? [] : next.AsSpan(1).ToArray());
    }

    /// <summary>The processor was let go: the firmware starts if the memory holds what it needs.</summary>
    public void ProcessorLetGo()
    {
        Runs = false;
        WhyNot = Check();
        if (WhyNot is not null)
        {
            return;
        }

        // The settings' length is replaced by the address of the firmware's own words.
        byte[] memory = _bus.MemoryBytes;
        uint top = WifiChipBusModel.MemoryLength - 4;
        Store(memory, top, WifiChipBusModel.MemoryStart + WifiChipBusModel.SharedOffset);
        _console.Clear();
        _console.Add($"RTE (SDIO-CDC) {Version} (bench) on BCM4381");
        _console.Add($"wl0: Broadcom BCM4381 802.11 Wireless Controller {Version}");
        if (Faults)
        {
            _console.Add("TRAP 4(23fc30): pc 5550c, lr 1a3b1, sp 23fc88");
            _console.Add("  r0 0, r1 18000000, r2 dead, r3 beef");
        }

        WriteShared(memory);
        Runs = !Faults;

        // A firmware that starts has a few events on of itself: the one about its interface is among them.
        Array.Clear(_mask);
        _mask[InterfaceEvent / 8] |= (byte)(1 << (int)(InterfaceEvent % 8));

        // A chip that woke says so, whether its host asked to be told or not.
        _bus.Signal(ChipWoke);
        if (Faults)
        {
            _bus.MailboxDataFromChipValue = FirmwareStopped;
            _bus.Signal(WordLeft);
        }
    }

    /// <summary>Whether function 2 reads ready, asked once: the firmware brings it some reads after it is turned on.</summary>
    public bool FunctionTwoReady(bool enabled)
    {
        if (!Runs || !enabled || NeverReadiesFunctionTwo)
        {
            _readyReads = 0;
            return false;
        }

        if (_readyReads++ < ReadyReadsBeforeReady)
        {
            return false;
        }

        if (_readyReads == ReadyReadsBeforeReady + 1)
        {
            // The host tells the version of the frames before it turns the function on.
            if (_bus.MailboxDataToChipValue != ProtocolVersion << 16)
            {
                _ledger.Violation($"wifi firmware: function 2 turned on with the frames' version told as 0x{_bus.MailboxDataToChipValue:X}");
            }

            _bus.MailboxDataFromChipValue = FirmwareReady | (ProtocolVersion << 16);
            _bus.Signal(WordLeft);
        }

        return true;
    }

    /// <summary>The host wrote the register it signals the firmware with.</summary>
    public void HostSignalled(uint value)
    {
        if ((value & HostAcknowledged) != 0)
        {
            if (_bus.MailboxDataFromChipValue == 0)
            {
                _ledger.Violation("wifi firmware: a word acknowledged that the firmware did not leave");
            }

            _bus.MailboxDataFromChipValue = 0;
        }

        if ((value & SendAgain) == 0)
        {
            return;
        }

        FramesAskedAgain++;
        if (_lastGiven is null)
        {
            _ledger.Violation("wifi firmware: a frame asked for again when none was given");
            return;
        }

        // The watch's own kernel ends the read of a frame before it asks for it again.
        if (_readSinceEnd)
        {
            _ledger.Violation("wifi firmware: a frame asked for again whose read was not ended");
        }

        // A word is left for the host once it has acknowledged the one before.
        if (_bus.MailboxDataFromChipValue != 0)
        {
            _ledger.Violation($"wifi firmware: a word left for the host while 0x{_bus.MailboxDataFromChipValue:X} was not acknowledged");
        }

        _reading = null;
        _toHost.Insert(0, _lastGiven);
        _bus.MailboxDataFromChipValue |= AgainReady;
        _bus.Signal(WordLeft);
    }

    /// <summary>The host ended the frame it was reading.</summary>
    public void EndRead()
    {
        _reading = null;
        _readSinceEnd = false;
    }

    /// <summary>The host ended the frame it was writing: what came of it is dropped.</summary>
    public void EndWrite()
    {
        _writing = null;
        WritesEnded++;
    }

    /// <summary>The host reads function 2: the bytes of the frame that waits, then zeros.</summary>
    public byte[] Read(int length)
    {
        byte[] bytes = new byte[length];
        if (_reading is null && _toHost.Count > 0)
        {
            _reading = _toHost[0];
            _toHost.RemoveAt(0);
            _readAt = 0;
            _lastGiven = _reading;
            FramesGiven++;
        }

        if (_reading is null)
        {
            // The queue reads empty; an answer that was held back is there the next time.
            if (_held is not null)
            {
                byte[] held = _held;
                _held = null;
                Give(0, held);
            }

            return bytes;
        }

        _readSinceEnd = true;
        int given = Math.Min(length, _reading.Length - _readAt);
        Array.Copy(_reading, _readAt, bytes, 0, given);
        _readAt += given;
        if (_readAt >= _reading.Length)
        {
            _reading = null;
        }

        return bytes;
    }

    /// <summary>
    /// The host wrote function 2. A frame says its own length in its first bytes: what a
    /// command brings past it fills the command up and is dropped, and a frame a command
    /// does not bring whole goes on in the next.
    /// </summary>
    public void Write(byte[] bytes)
    {
        if (!Runs)
        {
            _ledger.Violation("wifi firmware: a frame written with no firmware running");
            return;
        }

        if (bytes.Length < 4 || bytes.Length % 4 != 0)
        {
            _ledger.Violation($"wifi firmware: {bytes.Length} bytes written to function 2");
            return;
        }

        byte[] data = bytes;
        if (_writing is not null)
        {
            data = new byte[_writing.Length + bytes.Length];
            _writing.CopyTo(data, 0);
            bytes.CopyTo(data, _writing.Length);
            _writing = null;
        }

        int length = data[0] | (data[1] << 8);
        int check = data[2] | (data[3] << 8);
        if (((length ^ check) & 0xFFFF) != 0xFFFF || length < HeaderLength)
        {
            _ledger.Violation($"wifi firmware: a frame whose length does not check ({length:X} {check:X} in {data.Length})");
            return;
        }

        if (length > data.Length)
        {
            _writing = data;
            return;
        }

        byte count = data[4];
        int kind = data[5] & 0x0F;
        int offset = data[7];
        if (count != _hostCount)
        {
            _ledger.Violation($"wifi firmware: frame {count} when {_hostCount} was next");
        }

        // The firmware says in each frame it gives up to which of the host's it takes.
        byte room = (byte)(_granted - count);
        if (room == 0 || (room & 0x80) != 0)
        {
            _ledger.Violation($"wifi firmware: frame {count} sent past what the firmware takes ({_granted})");
        }

        _hostCount = (byte)(count + 1);
        FramesTaken++;
        if (kind != 0 || offset < HeaderLength || offset > length)
        {
            _ledger.Violation($"wifi firmware: a frame of kind {kind} with its content at {offset}, which the bench has no model of");
            return;
        }

        Control(data.AsSpan(offset, length - offset));
    }

    /// <summary>A control message: the question is answered in a frame of its own.</summary>
    private void Control(ReadOnlySpan<byte> message)
    {
        if (message.Length < ControlHeaderLength)
        {
            _ledger.Violation($"wifi firmware: a control message of {message.Length} bytes");
            return;
        }

        uint command = Load(message, 0);
        int asked = (int)Load(message, 4);
        uint flags = Load(message, 8);
        ReadOnlySpan<byte> body = message.Slice(ControlHeaderLength);
        bool writes = (flags & 0x02) != 0;
        if ((command == SetVariable || command == BringUp) != writes)
        {
            _ledger.Violation($"wifi firmware: command {command} with flags 0x{flags:X}");
        }

        // What the message says follows it is all there, up to what a frame carries.
        if (body.Length < Math.Min(asked, 1518 - ControlHeaderLength))
        {
            _ledger.Violation($"wifi firmware: a control message that names {asked} bytes and carries {body.Length}");
        }

        bool named = command == GetVariable || command == SetVariable;
        int end = named ? body.IndexOf((byte)0) : -1;
        string name = named ? (end < 0 ? string.Empty : Text(body.Slice(0, end))) : $"#{command}";
        Questions.Add(name);

        byte[] answer = new byte[writes ? 0 : Math.Max(0, asked)];
        int status = 0;
        if (command == BringUp)
        {
            // The radio comes up on four bytes of zero, as the watch's own kernel sends them.
            if (asked != 4 || body.Length < 4 || Load(body, 0) != 0)
            {
                _ledger.Violation($"wifi firmware: the radio brought up with {asked} bytes");
            }

            IsUp = true;
        }
        else if (!named)
        {
            status = NotSupported;
        }
        else if (writes)
        {
            status = Set(name, body.Slice(end + 1, Math.Max(0, Math.Min(asked, body.Length) - end - 1)));
        }
        else
        {
            status = Get(name, body.Slice(Math.Min(end + 1, body.Length)), answer);
        }

        if (AnswersNothing)
        {
            return;
        }

        byte[] reply = new byte[ControlHeaderLength + answer.Length];
        Store(reply, 0, command);
        Store(reply, 4, (uint)answer.Length);
        Store(reply, 8, (flags & 0xFFFF0002) | (status != 0 ? FailedFlag : 0));
        Store(reply, 12, (uint)status);
        answer.CopyTo(reply, ControlHeaderLength);

        if (EventBefore > 0)
        {
            Give(1, new byte[EventBefore]);
            EventBefore = 0;
        }

        if (RepeatsLastAnswer && _lastReply is not null)
        {
            Give(0, _lastReply);
            _held = reply;
        }
        else
        {
            Give(0, reply);
        }

        _lastReply = reply;
    }

    private int Get(string name, ReadOnlySpan<byte> parameters, byte[] answer)
    {
        byte[] value;
        switch (name)
        {
            case "event_msgs_ext":
                // Asked with the version and the length of the mask the host reads.
                if (parameters.Length < 4 || parameters[0] != 1 || parameters[1] != 0 || parameters[2] != MaskLength)
                {
                    _ledger.Violation("wifi firmware: the events' mask asked for without its version and its length");
                    return BadArgument;
                }

                value = new byte[4 + MaskLength];
                value[0] = 1;
                value[2] = MaskLength;
                _mask.CopyTo(value, 4);
                break;
            case "scan_ver":
                if (ScanVersion == 0)
                {
                    return NotSupported;
                }

                value = [1, 0, 6, 0, (byte)ScanVersion, 0];
                break;
            case "cap":
                value = Ascii(Capabilities + " \n");
                break;
            case "country":
                // The world's own rules, in a revision whose two low bytes differ.
                value = [(byte)'X', (byte)'Z', 0, 0, 0x02, 0x01, 0, 0, (byte)'X', (byte)'Z', 0, 0];
                break;
            case "cur_etheraddr":
                value = Address;
                break;
            case "ver":
                if (KnowsNoVersion)
                {
                    return NotSupported;
                }

                value = Ascii(VersionLine + "\n");
                break;
            case "clmver":
                value = Ascii($"API: 20.0 Data: bench.{Regulatory.Count} Compiler: 1.0\nCustomization: none\n");
                break;
            default:
                return NotSupported;
        }

        if (value.Length > answer.Length)
        {
            return BadArgument;
        }

        value.CopyTo(answer, 0);
        return 0;
    }

    private int Set(string name, ReadOnlySpan<byte> value)
    {
        if (name == "event_msgs_ext")
        {
            return SetMask(value);
        }

        if (name == "escan")
        {
            return StartScan(value);
        }

        if (name != "clmload")
        {
            return NotSupported;
        }

        // Twelve bytes say what the piece is: flags, the kind of table, its length, a checksum.
        if (value.Length < 12 || RefusesRegulatory)
        {
            return BadArgument;
        }

        int flags = value[0] | (value[1] << 8);
        int kind = value[2] | (value[3] << 8);
        int length = (int)Load(value, 4);
        if ((flags & LoaderVersionBits) != LoaderVersion || kind != 2 || length > value.Length - 12 || value.Length % 8 != 0)
        {
            _ledger.Violation($"wifi firmware: a piece of table with flags 0x{flags:X}, kind {kind}, {length} bytes in {value.Length}");
            return BadArgument;
        }

        bool first = (flags & FirstPiece) != 0;
        if (first == _tableBegun || RegulatoryComplete)
        {
            _ledger.Violation($"wifi firmware: a piece of table {(first ? "marked first after the first" : "before the one marked first")}");
            return BadArgument;
        }

        _tableBegun = true;
        Regulatory.AddRange(value.Slice(12, length).ToArray());
        RegulatoryComplete = (flags & LastPiece) != 0;
        return 0;
    }

    /// <summary>The host writes the mask of the events it wants: a version, what to do, the mask's length, a byte, then the mask.</summary>
    private int SetMask(ReadOnlySpan<byte> value)
    {
        if (value.Length != 4 + MaskLength || value[0] != 1 || value[1] != 3 || value[2] != MaskLength)
        {
            _ledger.Violation($"wifi firmware: a mask of events of {value.Length} bytes that starts {(value.Length > 2 ? $"{value[0]:X} {value[1]:X} {value[2]:X}" : "short")}");
            return BadArgument;
        }

        // The events it sends of itself stay: a host that clears them misses them.
        if ((value[4 + (int)(InterfaceEvent / 8)] & (1 << (int)(InterfaceEvent % 8))) == 0)
        {
            _ledger.Violation("wifi firmware: the mask written drops an event the firmware had on");
        }

        value.Slice(4).CopyTo(_mask);
        return 0;
    }

    /// <summary>
    /// The host orders a scan. The order is checked against the layout this firmware takes
    /// and against what the watch's own kernel asks: every channel, any network, the
    /// firmware's own times.
    /// </summary>
    private int StartScan(ReadOnlySpan<byte> order)
    {
        ScansAsked++;
        bool newer = ScanVersion != 0;
        int length = 8 + (newer ? 72 : 64);
        if (order.Length != length)
        {
            _ledger.Violation($"wifi firmware: a scan ordered in {order.Length} bytes, when the layout it takes has {length}");
            return BadArgument;
        }

        ReadOnlySpan<byte> what = order.Slice(8);
        uint version = Load(order, 0);
        int action = order[4] | (order[5] << 8);
        ushort number = (ushort)(order[6] | (order[7] << 8));
        int addressAt = newer ? 40 : 36;
        int kindAt = newer ? 46 : 42;
        int timesAt = newer ? 52 : 44;
        bool asKernel = version == (newer ? (uint)ScanVersion : 1u) && action == 1 && what[kindAt] == 2;
        for (int i = 0; i < 6; i++)
        {
            asKernel &= what[addressAt + i] == 0xFF;
        }

        for (int i = 0; i < 16; i++)
        {
            asKernel &= what[timesAt + i] == 0xFF;
        }

        // No name, no channel, an active scan.
        for (int i = newer ? 4 : 0; i < addressAt; i++)
        {
            asKernel &= what[i] == 0;
        }

        asKernel &= Load(what, timesAt + 16) == 0;
        if (newer)
        {
            asKernel &= (what[0] | (what[1] << 8)) == ScanVersion && (what[2] | (what[3] << 8)) == 72 && what[47] == 0x02 && Load(what, 48) == 0;
        }
        else
        {
            asKernel &= what[43] == 0;
        }

        if (!asKernel)
        {
            _ledger.Violation($"wifi firmware: a scan ordered that is not the one the watch's own kernel orders (version {version}, action {action})");
            return BadArgument;
        }

        if (!IsUp)
        {
            return NotUp;
        }

        LastScanNumber = number;
        if (RefusesScan || _scan.Count > 0)
        {
            return Busy;
        }

        // Each network in an event of its own, then one that says the scan is over; each
        // kept with a first byte that says which of the two it is.
        for (int i = 0; i < Air.Count && (AbortsScanAfter < 0 || i < AbortsScanAfter); i++)
        {
            ushort from = number;
            if (ResultsOfAnotherScan > 0)
            {
                ResultsOfAnotherScan--;
                from++;
            }

            _scan.Add(Prefixed(1, Result(Air[i], from)));
        }

        if (AbortsScanAfter >= 0)
        {
            _scan.Add([]);
        }
        else if (!NeverEndsScan)
        {
            _scan.Add(Prefixed(0, Result(null, number)));
        }

        _scanReads = 0;
        return 0;
    }

    private static byte[] Prefixed(byte first, byte[] bytes)
    {
        byte[] whole = new byte[bytes.Length + 1];
        whole[0] = first;
        bytes.CopyTo(whole, 1);
        return whole;
    }

    /// <summary>What a scan's event carries: twelve bytes about the result, then the network when there is one.</summary>
    private byte[] Result(ModelNetwork? network, ushort number)
    {
        int extra = NetworkVersion == 109 ? 0 : NewestExtra;
        int networkLength = network is null ? 0 : NetworkLength + extra + network.Elements.Length;
        byte[] result = new byte[12 + networkLength];
        Store(result, 0, (uint)result.Length);
        Store(result, 4, (uint)NetworkVersion);
        result[8] = (byte)number;
        result[9] = (byte)(number >> 8);
        result[10] = (byte)(network is null ? 0 : 1);
        if (network is null)
        {
            return result;
        }

        const int at = 12;
        Store(result, at, (uint)NetworkVersion);
        Store(result, at + 4, (uint)networkLength);
        network.Address.CopyTo(result, at + 8);
        result[at + 14] = 100;
        result[at + 16] = (byte)network.Capability;
        result[at + 17] = (byte)(network.Capability >> 8);
        result[at + 18] = (byte)network.Name.Length;
        network.Name.CopyTo(result, at + 19);
        result[at + 72] = (byte)network.ChannelWord;
        result[at + 73] = (byte)(network.ChannelWord >> 8);
        result[at + 78] = (byte)network.Signal;
        result[at + 79] = (byte)(network.Signal >> 8);
        result[at + 80] = unchecked((byte)-92);
        result[at + 88] = network.PrimaryChannel;
        int elementsAt = NetworkLength + extra;
        result[at + 116] = (byte)elementsAt;
        result[at + 117] = (byte)(elementsAt >> 8);
        Store(result, at + 120, (uint)network.Elements.Length);

        // What the newest layout adds is not zero, so that a driver that took the elements
        // to follow the first 132 bytes would read something that is no element.
        for (int i = 0; i < extra; i++)
        {
            result[at + NetworkLength + i] = 0xEE;
        }

        network.Elements.CopyTo(result, at + elementsAt);
        return result;
    }

    /// <summary>Sends an event the host asked for: in a packet of Broadcom's type, the high byte first.</summary>
    private void GiveEvent(uint number, uint status, byte[] data)
    {
        if ((_mask[number / 8] & (1 << (int)(number % 8))) == 0)
        {
            return;
        }

        // Ten bytes that say it is an event, the event's 48 bytes, what it carries, two bytes.
        byte[] body = new byte[10 + 48 + data.Length + 2];
        body[0] = 0x80;
        body[1] = 0x01;
        int counted = body.Length - 4;
        if (EventsToSpoil > 0)
        {
            EventsToSpoil--;
            counted += 4;
        }

        body[2] = (byte)(counted >> 8);
        body[3] = (byte)counted;
        body[6] = 0x10;
        body[7] = 0x18;
        body[9] = 1;
        const int at = 10;
        body[at + 1] = 2;
        StoreHigh(body, at + 4, number);
        StoreHigh(body, at + 8, status);
        StoreHigh(body, at + 20, (uint)data.Length);
        Address.CopyTo(body, at + 24);
        body[at + 30] = (byte)'w';
        body[at + 31] = (byte)'l';
        body[at + 32] = (byte)'0';
        data.CopyTo(body, at + 48);
        EventsGiven++;
        Give(EventsAsData ? DataKind : EventKind, Packet(0x886C, body));
    }

    /// <summary>A packet from the firmware as a frame carries it: four bytes and as many words as told, two addresses, a type, then the rest.</summary>
    private byte[] Packet(ushort type, byte[] body)
    {
        int start = 4 + (WordsBeforePacket * 4);
        byte[] content = new byte[start + 14 + body.Length];
        content[0] = 0x20;
        content[3] = (byte)WordsBeforePacket;
        for (int i = 4; i < start; i++)
        {
            content[i] = 0xDD;
        }

        Address.CopyTo(content, start);
        Address.CopyTo(content, start + 6);
        content[start + 6] |= 0x02;
        content[start + 12] = (byte)(type >> 8);
        content[start + 13] = (byte)type;
        body.CopyTo(content, start + 14);
        return content;
    }

    private static void StoreHigh(byte[] bytes, int at, uint value)
    {
        bytes[at] = (byte)(value >> 24);
        bytes[at + 1] = (byte)(value >> 16);
        bytes[at + 2] = (byte)(value >> 8);
        bytes[at + 3] = (byte)value;
    }

    /// <summary>Puts a frame in the queue to the host and signals it.</summary>
    private void Give(int kind, byte[] content)
    {
        int offset = AnswerOffset;
        int length = offset + content.Length;
        byte[] frame = new byte[length];
        int check = ~length;
        if (FramesToSpoil > 0)
        {
            FramesToSpoil--;
            check ^= 0x0100;
        }

        frame[0] = (byte)length;
        frame[1] = (byte)(length >> 8);
        frame[2] = (byte)check;
        frame[3] = (byte)(check >> 8);
        frame[4] = _ownCount++;
        frame[5] = (byte)kind;
        frame[7] = (byte)offset;
        _granted = (byte)(_hostCount + Window);
        frame[9] = _granted;
        content.CopyTo(frame, offset);
        _toHost.Add(frame);
        _bus.Signal(FramesWait);
    }

    /// <summary>What the memory must hold for a firmware to start; null when it does.</summary>
    private string? Check()
    {
        if (NeverStarts)
        {
            return "set never to start";
        }

        byte[] memory = _bus.MemoryBytes;
        uint first = Load(memory, 0);
        if (first == 0 || first != _bus.StartWord)
        {
            return $"address 0 holds {_bus.StartWord:X} and the memory starts with {first:X}";
        }

        uint top = WifiChipBusModel.MemoryLength - 4;
        uint token = Load(memory, (int)top);
        uint words = token & 0xFFFF;
        if (((~token >> 16) & 0xFFFF) != words || words == 0 || words * 4 > top)
        {
            return $"the settings' length reads {token:X}";
        }

        // The settings: texts ended by a zero each, the last one by two.
        Settings.Clear();
        uint at = top - (words * 4);
        StringBuilder text = new();
        while (at < top)
        {
            byte b = memory[at++];
            if (b != 0)
            {
                text.Append((char)b);
                continue;
            }

            if (text.Length == 0)
            {
                break;
            }

            Settings.Add(text.ToString());
            text.Clear();
        }

        if (Settings.Count == 0 || text.Length != 0)
        {
            return "the settings do not end";
        }

        for (int i = 0; i < Settings.Count; i++)
        {
            if (Settings[i].IndexOf('=') <= 0)
            {
                return $"a setting reads \"{Settings[i]}\"";
            }

            if (Settings[i].StartsWith("macaddr=", StringComparison.Ordinal))
            {
                // Six bytes in hexadecimal, a colon between two.
                string written = Settings[i].Substring(8);
                if (written.Length == 17)
                {
                    byte[] address = new byte[6];
                    for (int j = 0; j < 6; j++)
                    {
                        address[j] = (byte)((Digit(written[j * 3]) << 4) | Digit(written[(j * 3) + 1]));
                    }

                    Address = address;
                }
            }
        }

        return null;
    }

    /// <summary>Leaves the firmware's words, its console and the console's text in memory.</summary>
    private void WriteShared(byte[] memory)
    {
        uint shared = WifiChipBusModel.SharedOffset;
        uint console = WifiChipBusModel.ConsoleOffset;
        uint text = WifiChipBusModel.TextOffset;
        Array.Clear(memory, (int)shared, (int)(WifiChipBusModel.TextOffset + WifiChipBusModel.TextLength - shared));
        Store(memory, shared, SharedVersion | (Faults ? Trapped : 0));
        Store(memory, shared + 20, WifiChipBusModel.MemoryStart + console);
        Store(memory, shared + 28, Number);

        // The last line has no end yet: the firmware was still writing it.
        uint next = 0;
        for (int i = 0; i < _console.Count; i++)
        {
            byte[] line = Ascii(_console[i] + (i == _console.Count - 1 ? string.Empty : "\r\n"));
            line.CopyTo(memory, (int)(text + next));
            next += (uint)line.Length;
        }

        Store(memory, console + 8, WifiChipBusModel.MemoryStart + text);
        Store(memory, console + 12, WifiChipBusModel.TextLength);
        Store(memory, console + 16, next);
    }

    private static int Digit(char c)
    {
        return c >= '0' && c <= '9' ? c - '0' : c >= 'a' && c <= 'f' ? c - 'a' + 10 : c >= 'A' && c <= 'F' ? c - 'A' + 10 : 0;
    }

    private static byte[] Ascii(string text)
    {
        byte[] bytes = new byte[text.Length];
        for (int i = 0; i < text.Length; i++)
        {
            bytes[i] = (byte)text[i];
        }

        return bytes;
    }

    private static string Text(ReadOnlySpan<byte> bytes)
    {
        StringBuilder text = new();
        for (int i = 0; i < bytes.Length; i++)
        {
            text.Append((char)bytes[i]);
        }

        return text.ToString();
    }

    private static void Store(byte[] bytes, uint at, uint value)
    {
        bytes[at] = (byte)value;
        bytes[at + 1] = (byte)(value >> 8);
        bytes[at + 2] = (byte)(value >> 16);
        bytes[at + 3] = (byte)(value >> 24);
    }

    private static uint Load(ReadOnlySpan<byte> bytes, int at)
    {
        return bytes[at] | ((uint)bytes[at + 1] << 8) | ((uint)bytes[at + 2] << 16) | ((uint)bytes[at + 3] << 24);
    }
}
