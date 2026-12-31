using System;
using System.Collections.Generic;
using System.Text;

namespace GlieseOS.Drivers.Bench.Models;

/// <summary>
/// A model of the firmware the WiFi chip runs, as far as its host sees it: whether it starts
/// from what the host left in the chip's memory, the fast clock and the second function it
/// then brings, the words and the console it leaves in memory, the frames it takes and
/// gives through function 2, which carry the host's questions and its answers, and the
/// events it sends of itself: the networks a scan finds among those its radio is told it
/// hears (<see cref="ModelNetwork"/>), and how a join goes. Once it is on an access point,
/// it carries the messages of the exchange of keys to it and back
/// (<see cref="ModelAccessPoint"/>), takes the keys, and then gives the host what the
/// network broadcasts when those keys are the access point's. From then on it carries the
/// host's packets to a router and back (<see cref="ModelRouter"/>).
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
    private const int NotAssociated = -17;

    /// <summary>The commands about no variable that a join uses.</summary>
    private const uint SetInfrastructure = 20;
    private const uint GetAccessPoint = 23;
    private const uint Leave = 52;
    private const uint SetPowerSave = 86;
    private const uint OpenPort = 121;
    private const uint GetSignal = 127;

    /// <summary>
    /// The events of a join, and how one says it went. Three of them the watch's firmware
    /// sends of itself, asked for or not: what it asked the access point with, what the
    /// access point answered with, and lines of its own trace.
    /// </summary>
    private const uint JoinEnded = 0;
    private const uint Joining = 1;
    private const uint Trace = 52;
    private const uint AskedWith = 87;
    private const uint AnsweredWith = 88;
    private const uint Authenticated = 3;
    private const uint DeauthenticatedByThem = 6;
    private const uint Associated = 7;
    private const uint Link = 16;
    private const uint Failed = 1;
    private const uint TimedOut = 2;
    private const uint NoNetwork = 3;

    /// <summary>
    /// The type of the packets the exchange of keys travels in, and the reason an access
    /// point gives when that exchange got nowhere: the owner's said 2 to the watch, each
    /// time its first message went unanswered, where the standard has 15 for it.
    /// </summary>
    private const ushort KeyPacket = 0x888E;
    private const uint GaveUp = 2;

    /// <summary>How many times an access point sends a message that is not answered before it lets the station go.</summary>
    private const int MostSends = 3;

    /// <summary>The events: how many there are, the one of a scan, and how one says a scan goes on, is over or was given up.</summary>
    private const int EventCount = 209;
    private const int MaskLength = (EventCount + 7) / 8;
    private const int WatchMaskLength = 26;
    private const uint ScanResult = 69;
    private const uint InterfaceEvent = 54;
    private const uint Success = 0;
    private const uint Aborted = 4;
    private const uint Partial = 8;

    /// <summary>The frames an event or a network's packet comes in, and one of a kind no driver reads.</summary>
    private const int EventKind = 1;
    private const int DataKind = 2;
    private const int GroupKind = 3;

    /// <summary>The bit beside the kind that marks the frame of a group that only lists the lengths of the frames in it.</summary>
    private const int GroupList = 0x80;

    /// <summary>A kind no driver reads: the one the firmware's makers keep for their tests.</summary>
    private const int TestKind = 15;

    /// <summary>The length of function 2's blocks, which a group is read in.</summary>
    private const int GroupBlock = 256;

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
    private readonly List<byte[]> _soon = [];
    private readonly List<int> _soonKinds = [];
    private int _soonGiven;
    private byte[]? _spoiledGroup;
    private byte[]? _rightGroup;
    private int _spoiledAsked;
    private int _groupsInJoin;
    private readonly byte[] _mask = new byte[MaskLength];

    private byte[]? _writing;
    private byte[]? _reading;
    private int _readAt;
    private int _readAsked;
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
    private int _soonReads;
    private byte[] _element = [];
    private int _unansweredReads;
    private int _sends;
    private bool _awaitsAnswer;
    private bool _pairwiseIn;
    private bool _groupIn;
    private bool _trafficSent;
    private bool _isOpen;
    private bool _lastMessageTaken;
    private byte[]? _late;
    private int _lateReads;

    public WifiFirmwareModel(BenchLedger ledger, WifiChipBusModel bus)
    {
        _ledger = ledger;
        _bus = bus;
        Router = new ModelRouter(ledger);
        AccessPoint = new ModelAccessPoint(ledger);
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

    /// <summary>
    /// How it answers about its mask of events. A Pixel Watch 3's firmware leaves the first
    /// byte of the answer as the host sent it, where the watch's kernel sources have a
    /// version, and names a mask of 26 bytes, where they have 27: the model does the same
    /// unless told to answer by those sources.
    /// </summary>
    public bool AnswersMaskByTheSources { get; set; }

    /// <summary>How many frames with nothing after their header it sends when its radio comes up: a Pixel Watch 3's sent one.</summary>
    public int EmptyFrames { get; set; } = 1;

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

    /// <summary>The access point's side of the exchange of keys, for the network the firmware is on.</summary>
    public ModelAccessPoint AccessPoint { get; }

    /// <summary>
    /// The version of its own the firmware gives, which says the layout of a join's order
    /// it takes: the newer one from 17, from 16.1 and for 14.2 and 14.4. A firmware that
    /// does not know the question takes the first.
    /// </summary>
    public int OwnMajor { get; set; } = 16;

    public int OwnMinor { get; set; } = 2;

    public bool KnowsNoOwnVersion { get; set; }

    /// <summary>What the host set of a join's security, and of how the firmware behaves around one.</summary>
    public uint KeyManagement { get; private set; }

    public uint Authentication { get; private set; } = 0xFF;

    public uint Ciphers { get; private set; }

    public uint Infrastructure { get; private set; } = 0xFF;

    public uint PowerSave { get; private set; } = 2;

    public uint RoamingOff { get; private set; }

    public uint HoldsKeys { get; private set; }

    /// <summary>Whether it protects frames of management, which a host may read and turn off; and a firmware that does not know the question.</summary>
    public uint Protection { get; set; }

    public bool KnowsNoProtection { get; set; }

    /// <summary>A firmware that does not hold keys back until the last message has left, and one that refuses the host's other choices.</summary>
    public bool KnowsNoKeyHolding { get; set; }

    public bool RefusesChoices { get; set; }

    /// <summary>A firmware that refuses a setting of the security, by its name; one that refuses the order to join; and one that refuses keys or to open the port.</summary>
    public string RefusesSetting { get; set; } = string.Empty;

    public bool RefusesJoin { get; set; }

    public bool RefusesKeys { get; set; }

    /// <summary>A firmware that takes the station's key and refuses the one of what is broadcast.</summary>
    public bool RefusesBroadcastKey { get; set; }

    /// <summary>A firmware that takes both keys and then refuses to be told which ciphers are on.</summary>
    public bool RefusesCiphersAfterKeys { get; set; }

    public bool RefusesPort { get; set; }

    /// <summary>
    /// How a join goes wrong: nothing is ever said of it; the access point does not answer;
    /// the access point refuses the station; the access point is let go right after the link.
    /// </summary>
    public bool SaysNothingOfJoin { get; set; }

    public bool AccessPointIsSilent { get; set; }

    public bool AccessPointRefuses { get; set; }

    public bool DropsAfterLink { get; set; }

    /// <summary>The firmware stops hearing the access point right after the link: the link goes down with no goodbye from anyone.</summary>
    public bool LosesAccessPoint { get; set; }

    /// <summary>How many askings after an access point is left the firmware says its link is down; 0 for at once.</summary>
    public int ReadsBeforeLeaveIsSaid { get; set; }

    /// <summary>The last byte of the address of the one access point a join goes wrong with; -1 when it goes wrong with any.</summary>
    public int OnlyWrongWith { get; set; } = -1;

    /// <summary>The order things come in: the end of the join said before the link, and the access point's first message before the link.</summary>
    public bool EndsJoinBeforeLink { get; set; }

    public bool KeysBeforeLink { get; set; }

    /// <summary>A firmware that asks the access point with an element of its own making, and one that does not say what it asked with.</summary>
    public bool AsksWithOwnElement { get; set; }

    public bool KeepsNoRequest { get; set; }

    /// <summary>How many packets of the network's reach the host once the link is up, before the access point's first message.</summary>
    public int PacketsBeforeKeys { get; set; }

    /// <summary>Someone else on the network sends the station a first message of an exchange of keys, before the access point's.</summary>
    public bool StrangerSendsKeyMessage { get; set; }

    /// <summary>An access point that never starts the exchange of keys, and one that lets the station go once the keys are in.</summary>
    public bool AccessPointSendsNoKeys { get; set; }

    public bool DropsAfterKeys { get; set; }

    /// <summary>
    /// How the things a join has to say reach the host: each number is how many go together,
    /// in the order they come; past the last, one at a time. Two and more go as a group: a
    /// frame that lists their lengths, then one frame that holds them all, which is what a
    /// firmware does with frames that are ready together. The watch's sent what the access
    /// point answered with and the link that way on three tries of four, with the
    /// association's event as well on one, and once what it asked with and the
    /// authentication too: so the third and the fourth go together unless told otherwise.
    /// </summary>
    public List<int> GroupSizes { get; } = [1, 1, 2];

    /// <summary>
    /// How a group is laid out, which the sources leave to the firmware: where the first
    /// frame starts in it, the multiple each frame's room is filled up to, and whether the
    /// group says its length filled up to whole blocks.
    /// </summary>
    public int GroupOffset { get; set; } = HeaderLength;

    public int GroupAlign { get; set; } = 4;

    public bool GroupSaysWholeBlocks { get; set; }

    /// <summary>
    /// What is wrong with the groups given, and with how many copies of each before the
    /// right one comes when the host asks again. 1: no list comes before the group. 2: the
    /// list has a byte too many. 3: the list names a length shorter than a frame's headers.
    /// 4: the first length has no room for the group's own headers and a frame's. 5: the
    /// group is longer than its list says. 6: a frame's two lengths do not agree. 7: a frame
    /// says it is longer than its room. 8: a frame is of the control kind. 9: a frame's
    /// content starts past its end. 10: it starts inside the headers. 11: the group's first
    /// frame starts past the first room. 13: the list names no frame. 14: a frame says it
    /// is shorter than its own headers. 15: the list's lengths add up to more than a group
    /// can say of itself. And two things the watch's own kernel lets pass. 12: the last
    /// frame says it is longer than its room, but no longer than the blocks the group is
    /// read in. 16: the list gives the first frame the least room a list may, less than
    /// the frame takes, and the blocks read hold it all the same.
    /// </summary>
    public int GroupFault { get; set; }

    /// <summary>How many times the host must ask for a spoiled group again before the right one comes.</summary>
    public int GroupCopiesSpoiled { get; set; } = int.MaxValue;

    /// <summary>How many groups of a join come right before the ones that have the fault.</summary>
    public int GroupFaultFrom { get; set; }

    /// <summary>Each group ends with one frame more, of the data kind, that carries nothing.</summary>
    public bool GroupAddsEmpty { get; set; }

    /// <summary>Things that go alone go as a group all the same: a list of one length, then a group of one frame.</summary>
    public bool GroupsOfOne { get; set; }

    /// <summary>The longest read of function 2 that found no frame waiting: a host that reads a frame with a length nothing gave it asks for what is not there.</summary>
    public int LongestReadOfNothing { get; private set; }

    /// <summary>The groups given, the frames in them, and how many times the host asked for one again.</summary>
    public int GroupsGiven { get; private set; }

    public int FramesInGroups { get; private set; }

    public int GroupsAskedAgain { get; private set; }

    /// <summary>How many times the host asks what is signalled before an access point sends again a message that was not answered.</summary>
    public int ReadsBeforeSendingAgain { get; set; } = 150;

    /// <summary>How many of the access point's messages are lost on the way to the station's last one, so that the keys are sent again.</summary>
    public int LastMessagesLost { get; set; }

    /// <summary>What the network broadcasts once a station is on it: how many packets the host is given when the keys are right.</summary>
    public int Traffic { get; set; } = 6;

    /// <summary>The access point the firmware is on; null when on none.</summary>
    public ModelNetwork? JoinedTo { get; private set; }

    /// <summary>The joins asked for, the last order as it came, the keys given, as they came, and whether the port was opened.</summary>
    public int JoinsAsked { get; private set; }

    public byte[] LastJoinOrder { get; private set; } = [];

    public List<byte[]> KeysGiven { get; } = [];

    /// <summary>How many times the host wrote which ciphers are on.</summary>
    public int CiphersWritten { get; private set; }

    public bool PortIsOpen { get; private set; }

    /// <summary>The network packets the host sent, and the times it left an access point.</summary>
    public int PacketsTaken { get; private set; }

    public int Leaves { get; private set; }

    /// <summary>Whether both keys the firmware has are the access point's.</summary>
    public bool KeysAreRight => _pairwiseIn && _groupIn;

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
        _soon.Clear();
        _soonKinds.Clear();
        _soonReads = 0;
        _soonGiven = 0;
        _groupsInJoin = 0;
        _spoiledGroup = null;
        _rightGroup = null;
        _spoiledAsked = 0;
        ForgetJoin();
        _element = [];
        KeyManagement = 0;
        Authentication = 0xFF;
        Ciphers = 0;
        Infrastructure = 0xFF;
        PowerSave = 2;
        RoamingOff = 0;
        HoldsKeys = 0;
        Array.Clear(_mask);
    }

    /// <summary>The firmware is on no access point any more.</summary>
    private void ForgetJoin()
    {
        JoinedTo = null;
        PortIsOpen = false;
        _awaitsAnswer = false;
        _unansweredReads = 0;
        _sends = 0;
        _pairwiseIn = false;
        _groupIn = false;
        _trafficSent = false;
        _isOpen = false;
        _lastMessageTaken = false;
    }

    /// <summary>The host asked what is signalled: time passes, and a scan that runs reports its next network when it is due.</summary>
    public void SignalsRead()
    {
        if (!Runs || _toHost.Count > 0 || _reading is not null)
        {
            return;
        }

        if (_late is not null && --_lateReads <= 0)
        {
            Soon(_late, EventKind);
            _late = null;
        }

        // What a join has to say comes one thing at a time, as a scan's results do.
        if (_soon.Count > 0)
        {
            if (++_soonReads >= ReadsBetweenResults)
            {
                _soonReads = 0;
                int together = Math.Min(_soonGiven < GroupSizes.Count ? GroupSizes[_soonGiven] : 1, _soon.Count);
                _soonGiven++;
                if (together > 1 || GroupsOfOne)
                {
                    GiveGroup(_soonKinds.GetRange(0, together), _soon.GetRange(0, together));
                    _soon.RemoveRange(0, together);
                    _soonKinds.RemoveRange(0, together);
                    return;
                }

                byte[] next = _soon[0];
                int kind = _soonKinds[0];
                _soon.RemoveAt(0);
                _soonKinds.RemoveAt(0);
                Give(kind, next);
            }

            return;
        }

        AccessPointWaits();
        if (_scan.Count == 0)
        {
            return;
        }

        if (++_scanReads < ReadsBetweenResults)
        {
            return;
        }

        _scanReads = 0;
        byte[] result = _scan[0];
        _scan.RemoveAt(0);
        if (SendsOtherThings)
        {
            // None of these is a result: an event of another kind when the host asked for it, a packet of the network's, a frame of a kind no driver reads.
            GiveEvent(InterfaceEvent, Success, new byte[8]);
            Give(DataKind, Packet(0x0806, new byte[28]));
            Give(TestKind, new byte[16]);
        }

        GiveEvent(ScanResult, result.Length == 0 ? Aborted : result[0] == 0 ? Success : Partial, result.Length == 0 ? [] : result.AsSpan(1).ToArray());
    }

    /// <summary>Time passes for an access point that waits for the station's answer: it sends its message again, then lets the station go.</summary>
    private void AccessPointWaits()
    {
        ModelNetwork? on = JoinedTo;
        if (on is null || !_awaitsAnswer || ++_unansweredReads < ReadsBeforeSendingAgain)
        {
            return;
        }

        _unansweredReads = 0;
        if (++_sends >= MostSends)
        {
            _awaitsAnswer = false;
            Soon(EventPacket(DeauthenticatedByThem, Success, GaveUp, 0, on.Address, []), EventKind);
            Soon(EventPacket(Link, Success, GaveUp, 0, on.Address, []), EventKind);
            return;
        }

        byte[]? again = AccessPoint.ThirdAgain() ?? (AccessPoint.TookSecond ? null : AccessPoint.FirstMessage());
        if (again is not null)
        {
            Soon(FromAccessPoint(on, again), DataKind);
        }
    }

    /// <summary>Keeps something for the host to be given a few askings later, after what is already kept.</summary>
    private void Soon(byte[]? content, int kind)
    {
        if (content is null)
        {
            return;
        }

        _soon.Add(content);
        _soonKinds.Add(kind);
    }

    /// <summary>A packet of the exchange of keys from the access point, as a frame carries it.</summary>
    private byte[] FromAccessPoint(ModelNetwork from, byte[] message)
    {
        return Packet(KeyPacket, message, from.Address, Address);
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

        // A firmware that starts has a few events on of itself: the one about its interface is
        // among them, and the three the watch's sent during a join that no driver had asked for.
        Array.Clear(_mask);
        uint[] ofItself = [InterfaceEvent, Trace, AskedWith, AnsweredWith];
        for (int i = 0; i < ofItself.Length; i++)
        {
            _mask[ofItself[i] / 8] |= (byte)(1 << (int)(ofItself[i] % 8));
        }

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
        byte[] again = _lastGiven;
        if (_spoiledGroup is not null && ReferenceEquals(_lastGiven, _spoiledGroup))
        {
            GroupsAskedAgain++;
            if (++_spoiledAsked >= GroupCopiesSpoiled && _rightGroup is not null)
            {
                again = _rightGroup;
                _spoiledGroup = null;
            }
        }

        _toHost.Insert(0, again);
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
            _readAsked = 0;
            _lastGiven = _reading;
            FramesGiven++;
        }

        if (_reading is null)
        {
            LongestReadOfNothing = Math.Max(LongestReadOfNothing, length);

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
        _readAsked += length;
        if (_readAt >= _reading.Length)
        {
            // The watch's own kernel reads a group in whole blocks of function 2, whatever its length.
            if (_reading.Length > HeaderLength && _reading[5] == GroupKind && _readAsked % GroupBlock != 0)
            {
                _ledger.Violation($"wifi firmware: a group of {_reading.Length} bytes read in {_readAsked}, which is not whole blocks");
            }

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
        if ((kind != 0 && kind != DataKind) || offset < HeaderLength || offset > length)
        {
            _ledger.Violation($"wifi firmware: a frame of kind {kind} with its content at {offset}, which the bench has no model of");
            return;
        }

        if (kind == DataKind)
        {
            // A packet is taken only when room is left for a control message after it.
            if (room == 1)
            {
                _ledger.Violation($"wifi firmware: a packet sent in the last frame the firmware takes ({_granted})");
            }

            TakePacket(data.AsSpan(offset, length - offset));
            return;
        }

        Control(data.AsSpan(offset, length - offset));
    }

    /// <summary>What is behind its access points.</summary>
    public ModelRouter Router { get; }

    /// <summary>The network's packets it took from the host, and the key of what is broadcast changed under way: how many times the host gave one that is the access point's.</summary>
    public int NetworkPackets { get; private set; }

    public int BroadcastKeysChanged { get; private set; }

    /// <summary>A packet of the network's reaches the host.</summary>
    /// <param name="packet">The packet, from the address it goes to.</param>
    public void FromNetwork(ReadOnlySpan<byte> packet)
    {
        Soon(Packet((ushort)((packet[12] << 8) | packet[13]), packet.Slice(14).ToArray(), packet.Slice(6, 6).ToArray(), packet.Slice(0, 6).ToArray()), DataKind);
    }

    /// <summary>The access point changes the key of what it broadcasts, and says so to the station.</summary>
    /// <param name="message">The message in the place of the access point's own; null for that one.</param>
    public void ChangeBroadcastKey(byte[]? message = null)
    {
        Soon(FromAccessPoint(JoinedTo!, message ?? AccessPoint.GroupMessage()), DataKind);
    }

    /// <summary>The access point lets the station go.</summary>
    public void LetGo()
    {
        Soon(EventPacket(DeauthenticatedByThem, Success, 2, 0, JoinedTo!.Address, []), EventKind);
        Soon(EventPacket(Link, Success, 2, 0, JoinedTo.Address, []), EventKind);
    }

    /// <summary>A packet of the station's for the network, which only a station with its keys in and its port open sends.</summary>
    private void TakeNetworkPacket(ReadOnlySpan<byte> packet, byte priority)
    {
        NetworkPackets++;
        if ((!_isOpen && (!PortIsOpen || !KeysAreRight)) || priority != 0 || packet.Length > 1514 || !packet.Slice(6, 6).SequenceEqual(Address))
        {
            _ledger.Violation($"wifi firmware: a packet of {packet.Length} bytes for the network with priority {priority}, before the port is open, too long or from another station");
            return;
        }

        byte[]? answer = Router.Take(packet);
        if (answer is not null)
        {
            FromNetwork(answer);
        }

        byte[]? next = Router.Next();
        if (next is not null)
        {
            FromNetwork(next);
        }

        // It says in its frames how many more it takes: with nothing else to say when the
        // host has sent all it may, it sends one with nothing after its header.
        if ((byte)(_granted - _hostCount) <= 1)
        {
            Give(DataKind, []);
        }
    }

    /// <summary>A network packet from the host: a message of the exchange of keys to the access point the firmware is on, or a packet for the network behind it.</summary>
    private void TakePacket(ReadOnlySpan<byte> content)
    {
        PacketsTaken++;
        ModelNetwork? on = JoinedTo;
        if (content.Length < 4 + 14 || content[0] != 0x20 || content[2] != 0 || content[3] != 0)
        {
            _ledger.Violation($"wifi firmware: a packet of {content.Length} bytes that starts {(content.Length > 3 ? $"{content[0]:X} {content[1]:X} {content[2]:X} {content[3]:X}" : "short")}");
            return;
        }

        ReadOnlySpan<byte> packet = content.Slice(4);
        int type = (packet[12] << 8) | packet[13];
        if (on is not null && type != KeyPacket)
        {
            TakeNetworkPacket(packet, content[1]);
            return;
        }

        if (on is null || !packet.Slice(0, 6).SequenceEqual(on.Address) || !packet.Slice(6, 6).SequenceEqual(Address))
        {
            _ledger.Violation($"wifi firmware: a packet of type {type:X} sent {(on is null ? "with no access point" : "that is not from the station to its access point")}");
            return;
        }

        // The watch's own kernel sends these before anything else that waits.
        if (content[1] != 7)
        {
            _ledger.Violation($"wifi firmware: a message of the exchange of keys sent with priority {content[1]}");
        }

        bool hadFourth = AccessPoint.TookFourth;
        byte[]? answer = AccessPoint.Take(packet.Slice(14));
        if (answer is not null)
        {
            // The station's second message checked: the keys go back, and are waited on.
            _sends = 0;
            _unansweredReads = 0;
            _awaitsAnswer = true;
            Soon(FromAccessPoint(on, answer), DataKind);
            return;
        }

        if (AccessPoint.TookFourth && !hadFourth)
        {
            _lastMessageTaken = true;
            if (LastMessagesLost > 0)
            {
                // Lost on the way: the access point never saw it, and sends its keys again.
                LastMessagesLost--;
                AccessPoint.ForgetFourth();
                return;
            }

            _awaitsAnswer = false;
        }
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
        bool reads = command == GetVariable || command == GetAccessPoint || command == GetSignal;
        if (reads == writes)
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
            for (int i = 0; i < EmptyFrames; i++)
            {
                Give(DataKind, []);
            }
        }
        else if (!named)
        {
            status = Command(command, body.Slice(0, Math.Min(Math.Max(0, asked), body.Length)), answer);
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

                if (AnswersMaskByTheSources)
                {
                    value = new byte[4 + MaskLength];
                    value[0] = 1;
                    value[2] = MaskLength;
                    _mask.CopyTo(value, 4);
                }
                else
                {
                    value = new byte[4 + WatchMaskLength];
                    value[0] = (byte)name[0];
                    value[2] = WatchMaskLength;
                    _mask.AsSpan(0, WatchMaskLength).CopyTo(value.AsSpan(4));
                }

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
            case "wlc_ver":
                if (KnowsNoOwnVersion)
                {
                    return NotSupported;
                }

                // Eight words of two bytes: a version, a length, four numbers of the release, then the two a host reads.
                value = [1, 0, 16, 0, 20, 0, 27, 0, 0x45, 0x2F, 18, 0, (byte)OwnMajor, 0, (byte)OwnMinor, 0];
                break;
            case "mfp":
                if (KnowsNoProtection)
                {
                    return NotSupported;
                }

                value = Bytes(Protection);
                break;
            case "wsec":
                value = Bytes(Ciphers);
                break;
            case "wpa_auth":
                value = Bytes(KeyManagement);
                break;
            case "assoc_info":
                return AssociationInfo(answer);
            case "assoc_req_ies":
                value = RequestElements();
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

        if (name == RefusesSetting)
        {
            return BadArgument;
        }

        switch (name)
        {
            case "wpa_auth":
                KeyManagement = Word(name, value);
                return 0;
            case "auth":
                Authentication = Word(name, value);
                return 0;
            case "wsec":
                if (RefusesCiphersAfterKeys && JoinedTo is not null && KeysGiven.Count != 0)
                {
                    return BadArgument;
                }

                Ciphers = Word(name, value);
                CiphersWritten++;
                return 0;
            case "mfp":
                Protection = Word(name, value);
                return KnowsNoProtection ? NotSupported : 0;
            case "roam_off":
                RoamingOff = RefusesChoices ? RoamingOff : Word(name, value);
                return RefusesChoices ? NotSupported : 0;
            case "buf_key_b4_m4":
                HoldsKeys = KnowsNoKeyHolding || RefusesChoices ? 0 : Word(name, value);
                return KnowsNoKeyHolding || RefusesChoices ? NotSupported : 0;
            case "wpaie":
                _element = value.ToArray();
                return 0;
            case "join":
                return StartJoin(value);
            case "wsec_key":
                return TakeKey(value);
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
        byte[]? packet = EventPacket(number, status, 0, 0, Address, data);
        if (packet is not null)
        {
            Give(EventsAsData ? DataKind : EventKind, packet);
        }
    }

    /// <summary>An event as a frame carries it; null for one the host did not ask for.</summary>
    /// <param name="about">The address the event is about.</param>
    private byte[]? EventPacket(uint number, uint status, uint reason, ushort flags, byte[] about, byte[] data)
    {
        if ((_mask[number / 8] & (1 << (int)(number % 8))) == 0)
        {
            return null;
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
        body[at + 2] = (byte)(flags >> 8);
        body[at + 3] = (byte)flags;
        StoreHigh(body, at + 4, number);
        StoreHigh(body, at + 8, status);
        StoreHigh(body, at + 12, reason);
        StoreHigh(body, at + 20, (uint)data.Length);
        about.CopyTo(body, at + 24);
        body[at + 30] = (byte)'w';
        body[at + 31] = (byte)'l';
        body[at + 32] = (byte)'0';
        data.CopyTo(body, at + 48);
        EventsGiven++;
        return Packet(0x886C, body);
    }

    /// <summary>A packet from the firmware itself as a frame carries it.</summary>
    private byte[] Packet(ushort type, byte[] body)
    {
        byte[] own = (byte[])Address.Clone();
        own[0] |= 0x02;
        return Packet(type, body, own, Address);
    }

    /// <summary>A packet as a frame carries it to the host: four bytes and as many words as told, the address it goes to, the one it comes from, a type, then the rest.</summary>
    private byte[] Packet(ushort type, byte[] body, byte[] from, byte[] to)
    {
        int start = 4 + (WordsBeforePacket * 4);
        byte[] content = new byte[start + 14 + body.Length];
        content[0] = 0x20;
        content[3] = (byte)WordsBeforePacket;
        for (int i = 4; i < start; i++)
        {
            content[i] = 0xDD;
        }

        to.CopyTo(content, start);
        from.CopyTo(content, start + 6);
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
        _toHost.Add(Frame(kind, content, AnswerOffset));
        _bus.Signal(FramesWait);
    }

    /// <summary>
    /// Puts several frames in the queue to the host as one group: a frame of the group kind
    /// that lists the room each has, then a frame of that kind that holds them, each a whole
    /// frame with its own headers. The first room starts with the group's own headers. What
    /// fills a room up after its frame is not zero, so that a driver that took a room for a
    /// frame would hand over what no frame carried.
    /// </summary>
    private void GiveGroup(List<int> kinds, List<byte[]> contents)
    {
        int fault = _groupsInJoin++ >= GroupFaultFrom ? GroupFault : 0;
        if (GroupAddsEmpty)
        {
            kinds.Add(DataKind);
            contents.Add([]);
        }

        int count = contents.Count;
        byte[][] frames = new byte[count][];
        int[] rooms = new int[count];
        int total = 0;
        byte[] list = new byte[fault == 13 ? 0 : (2 * count) + (fault == 2 ? 1 : 0)];
        byte listCount = _ownCount++;
        for (int i = 0; i < count; i++)
        {
            int kind = fault == 8 && i == count - 1 ? 0 : kinds[i];
            frames[i] = Frame(kind, contents[i], AnswerOffset);
            int room = frames[i].Length + (i == 0 ? GroupOffset : 0);
            room = (room + GroupAlign - 1) / GroupAlign * GroupAlign;
            rooms[i] = room;
            total += room;
            int said = fault == 3 && i == count - 1 ? HeaderLength - 1 : fault == 4 && i == 0 ? (2 * HeaderLength) - 1 : fault == 15 ? 0x8000 : room;
            if (fault == 16 && i == 0)
            {
                said = 2 * HeaderLength;
            }
            if (fault != 13)
            {
                list[2 * i] = (byte)said;
                list[(2 * i) + 1] = (byte)(said >> 8);
            }
        }

        byte[] group = new byte[total];
        Array.Fill(group, (byte)0xEE);
        int at = 0;
        for (int i = 0; i < count; i++)
        {
            byte[] frame = frames[i];
            if (i == 0 && fault == 7)
            {
                Store16(frame, 0, rooms[0] - GroupOffset + 4);
                Store16(frame, 2, ~(rooms[0] - GroupOffset + 4));
            }

            if (i == count - 1)
            {
                switch (fault)
                {
                    case 6:
                        frame[2] ^= 0x01;
                        break;
                    case 12:
                        Store16(frame, 0, rooms[i] + 4);
                        Store16(frame, 2, ~(rooms[i] + 4));
                        break;
                    case 14:
                        Store16(frame, 0, HeaderLength - 4);
                        Store16(frame, 2, ~(HeaderLength - 4));
                        break;
                    case 9:
                        frame[7] = (byte)(frame.Length + 1);
                        break;
                    case 10:
                        frame[7] = HeaderLength - 1;
                        break;
                }
            }

            frame.CopyTo(group, i == 0 ? GroupOffset : at);
            at += rooms[i];
        }

        // The group's own headers: its length, the count of its first frame, its kind, where that frame starts.
        int says = GroupSaysWholeBlocks ? (total + GroupBlock - 1) / GroupBlock * GroupBlock : total;
        if (fault == 5)
        {
            says += 512;
        }

        Array.Clear(group, 0, HeaderLength);
        Store16(group, 0, says);
        Store16(group, 2, ~says);
        group[4] = frames[0][4];
        group[5] = GroupKind;
        group[7] = (byte)(fault == 11 ? rooms[0] - HeaderLength + 1 : GroupOffset);
        group[9] = _granted;

        // The list goes first, in a frame that would be an ordinary one but for its kind.
        byte[] listFrame = new byte[HeaderLength + list.Length];
        Store16(listFrame, 0, listFrame.Length);
        Store16(listFrame, 2, ~listFrame.Length);
        listFrame[4] = listCount;
        listFrame[5] = GroupKind | GroupList;
        listFrame[7] = HeaderLength;
        listFrame[9] = _granted;
        list.CopyTo(listFrame, HeaderLength);
        if (fault != 1)
        {
            _toHost.Add(listFrame);
        }

        _toHost.Add(group);
        GroupsGiven++;
        FramesInGroups += count;
        if (fault != 0 && fault != 12 && fault != 16)
        {
            // The same frames as they should have come, for the host that asks again often enough.
            _spoiledGroup = group;
            _spoiledAsked = 0;
            _rightGroup = RightGroup(frames, rooms, total, kinds);
        }

        _bus.Signal(FramesWait);
    }

    /// <summary>The group a spoiled one should have been: the same frames in the same rooms, nothing wrong with any.</summary>
    private byte[] RightGroup(byte[][] frames, int[] rooms, int total, List<int> kinds)
    {
        byte[] group = new byte[total];
        Array.Fill(group, (byte)0xEE);
        int at = 0;
        for (int i = 0; i < frames.Length; i++)
        {
            byte[] frame = (byte[])frames[i].Clone();
            Store16(frame, 0, frame.Length);
            Store16(frame, 2, ~frame.Length);
            frame[5] = (byte)kinds[i];
            frame[7] = (byte)AnswerOffset;
            frame.CopyTo(group, i == 0 ? GroupOffset : at);
            at += rooms[i];
        }

        Array.Clear(group, 0, HeaderLength);
        Store16(group, 0, total);
        Store16(group, 2, ~total);
        group[4] = frames[0][4];
        group[5] = GroupKind;
        group[7] = (byte)GroupOffset;
        group[9] = _granted;
        return group;
    }

    private static void Store16(byte[] bytes, int at, int value)
    {
        bytes[at] = (byte)value;
        bytes[at + 1] = (byte)(value >> 8);
    }

    /// <summary>A frame as it goes to the host: its length twice, its count, its kind, where what it carries starts, and how far the host may count.</summary>
    private byte[] Frame(int kind, byte[] content, int offset)
    {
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
        return frame;
    }

    /// <summary>A command that is about no variable.</summary>
    private int Command(uint command, ReadOnlySpan<byte> body, byte[] answer)
    {
        ModelNetwork? on = JoinedTo;
        switch (command)
        {
            case SetInfrastructure:
                if (RefusesSetting == "infra")
                {
                    return BadArgument;
                }

                Infrastructure = Word("infra", body);
                return 0;
            case SetPowerSave:
                PowerSave = RefusesChoices ? PowerSave : Word("pm", body);
                return RefusesChoices ? NotSupported : 0;
            case GetAccessPoint:
                if (on is null || answer.Length < 6)
                {
                    return NotAssociated;
                }

                on.Address.CopyTo(answer, 0);
                return 0;
            case GetSignal:
                if (on is null || answer.Length < 12)
                {
                    return NotAssociated;
                }

                Bytes(unchecked((uint)(on.Signal + 2))).CopyTo(answer, 0);
                return 0;
            case OpenPort:
                // The watch's own system opens the port once both keys are in, for the access point it is on.
                if (on is null || body.Length != 6 || !body.SequenceEqual(on.Address))
                {
                    _ledger.Violation($"wifi firmware: the port opened {(on is null ? "with no access point" : "for another address than the access point's")}");
                    return NotAssociated;
                }

                if (KeysGiven.Count < 2)
                {
                    _ledger.Violation($"wifi firmware: the port opened with {KeysGiven.Count} keys in");
                }

                if (RefusesPort)
                {
                    return NotSupported;
                }

                PortIsOpen = true;
                return 0;
            case Leave:
                // Twelve bytes: the reason, then the access point left.
                if (body.Length != 12 || Load(body, 0) != 3)
                {
                    _ledger.Violation($"wifi firmware: an access point left in {body.Length} bytes");
                    return BadArgument;
                }

                Leaves++;
                if (on is not null)
                {
                    if (!body.Slice(4, 6).SequenceEqual(on.Address))
                    {
                        _ledger.Violation("wifi firmware: another access point left than the one the firmware is on");
                    }

                    // The firmware says the link is down, a few askings later, or as late as it is told to.
                    byte[] left = on.Address;
                    ForgetJoin();
                    _soon.Clear();
                    _soonKinds.Clear();
                    byte[]? down = EventPacket(Link, Success, 3, 0, left, []);
                    if (ReadsBeforeLeaveIsSaid == 0)
                    {
                        Soon(down, EventKind);
                    }
                    else
                    {
                        _late = down;
                        _lateReads = ReadsBeforeLeaveIsSaid;
                    }
                }

                return 0;
            default:
                return NotSupported;
        }
    }

    /// <summary>A number the host wrote: four bytes.</summary>
    private uint Word(string name, ReadOnlySpan<byte> value)
    {
        if (value.Length != 4)
        {
            _ledger.Violation($"wifi firmware: {name} written in {value.Length} bytes");
            return 0;
        }

        return Load(value, 0);
    }

    private static byte[] Bytes(uint value)
    {
        return [(byte)value, (byte)(value >> 8), (byte)(value >> 16), (byte)(value >> 24)];
    }

    /// <summary>
    /// The host orders a join. The order is checked against the layout this firmware takes
    /// and against what the watch's own kernel sends for an access point it names with its
    /// channel, and the security set before it against what that kernel sets for WPA2 with
    /// a passphrase.
    /// </summary>
    private int StartJoin(ReadOnlySpan<byte> order)
    {
        JoinsAsked++;
        LastJoinOrder = order.ToArray();
        bool newer = !KnowsNoOwnVersion && (OwnMajor >= 17 || (OwnMajor == 16 && OwnMinor >= 1) || (OwnMajor == 14 && (OwnMinor == 2 || OwnMinor == 4)));
        int start = newer ? 4 : 0;
        int look = start + 36;
        int association = look + 20 + (newer ? 4 : 0);
        int length = association + 12 + 2;
        if (order.Length != length)
        {
            _ledger.Violation($"wifi firmware: a join ordered in {order.Length} bytes, when the layout it takes has {length}");
            return BadArgument;
        }

        // The watch's own kernel writes neither layout's version, and leaves the firmware the kind of look and the time away.
        int nameLength = (int)Load(order, start);
        bool asKernel = nameLength > 0 && nameLength <= 32;
        for (int i = 0; i < start; i++)
        {
            asKernel &= order[i] == 0;
        }

        for (int i = look + 20; i < association; i++)
        {
            asKernel &= order[i] == 0;
        }

        for (int i = start + 4 + Math.Min(Math.Max(nameLength, 0), 32); i < look; i++)
        {
            asKernel &= order[i] == 0;
        }

        asKernel &= order[look] == 0xFF && order[look + 1] == 0 && order[look + 2] == 0 && order[look + 3] == 0;
        asKernel &= Load(order, look + 4) == 16 && Load(order, look + 8) == 320 && Load(order, look + 12) == 400 && Load(order, look + 16) == 0xFFFFFFFF;
        asKernel &= order[association + 6] == 0 && order[association + 7] == 0 && Load(order, association + 8) == 1;
        if (!asKernel)
        {
            _ledger.Violation($"wifi firmware: a join ordered that is not the one the watch's own kernel orders (name of {nameLength}, look {order[look]:X} {Load(order, look + 4)} {Load(order, look + 8)} {Load(order, look + 12)})");
            return BadArgument;
        }

        if (!IsUp)
        {
            return NotUp;
        }

        if (Infrastructure != 1)
        {
            _ledger.Violation($"wifi firmware: a join ordered with the kind of network set to {Infrastructure:X}");
        }

        if (JoinedTo is not null)
        {
            _ledger.Violation("wifi firmware: a join ordered while on an access point that was not left");
        }

        if (RefusesJoin)
        {
            return BadArgument;
        }

        ReadOnlySpan<byte> name = order.Slice(start + 4, nameLength);
        ReadOnlySpan<byte> address = order.Slice(association, 6);
        int channel = order[association + 12] | (order[association + 13] << 8);
        ModelNetwork? found = null;
        for (int i = 0; i < Air.Count && found is null; i++)
        {
            if (name.SequenceEqual(Air[i].Name) && address.SequenceEqual(Air[i].Address) && channel == Air[i].JoinChannelWord)
            {
                found = Air[i];
            }
        }

        _soon.Clear();
        _soonKinds.Clear();
        _soonReads = 0;
        _soonGiven = 0;
        _groupsInJoin = 0;
        if (SaysNothingOfJoin && (OnlyWrongWith < 0 || address[5] == OnlyWrongWith))
        {
            return 0;
        }

        bool wrong = found is not null && (OnlyWrongWith < 0 || found.Address[5] == OnlyWrongWith);
        if (found is null || (wrong && AccessPointIsSilent))
        {
            // An access point that is not there, or does not answer: the join ends without a link.
            Soon(EventPacket(JoinEnded, found is null ? NoNetwork : TimedOut, 0, 0, address.ToArray(), []), EventKind);
            return 0;
        }

        // What the watch's own kernel sets before it joins a WPA2 network with a passphrase.
        bool withPassphrase = found.Security.Length > 2 && found.Security[0] == 48;
        if (withPassphrase && (KeyManagement != 0x80 || Authentication != 0 || Ciphers != 4 || _element.Length < 2 || _element[0] != 48 || _element[1] != _element.Length - 2))
        {
            _ledger.Violation($"wifi firmware: a join ordered with the security set to {KeyManagement:X} {Authentication:X} {Ciphers:X} and an element of {_element.Length} bytes");
        }

        // And before it joins one that asks for nothing.
        bool open = found.Security.Length == 0 && (found.Capability & ModelNetwork.Private) == 0;
        if (open && (KeyManagement != 0 || Authentication != 0 || Ciphers != 0 || _element.Length != 0))
        {
            _ledger.Violation($"wifi firmware: an open network joined with the security set to {KeyManagement:X} {Authentication:X} {Ciphers:X} and an element of {_element.Length} bytes");
        }

        // From here on the events come in the order the watch's firmware sent them on the join
        // that went through: 87 3 88 16 7 1 0 52 52.
        Soon(EventPacket(AskedWith, Success, 0, 0, found.Address, AskedElement()), EventKind);
        Soon(EventPacket(Authenticated, Success, 0, 0, found.Address, []), EventKind);
        if (wrong && AccessPointRefuses)
        {
            // Seventeen: an access point that has no room for one more station.
            Soon(EventPacket(Associated, Failed, 17, 0, found.Address, []), EventKind);
            Soon(EventPacket(JoinEnded, Failed, 0, 0, found.Address, []), EventKind);
            return 0;
        }

        JoinedTo = found;
        KeysGiven.Clear();
        PortIsOpen = false;
        _pairwiseIn = false;
        _groupIn = false;
        _trafficSent = false;
        _lastMessageTaken = false;
        AccessPoint.Associate(found, Address, AskedElement());
        byte[]? first = withPassphrase && !(wrong && AccessPointSendsNoKeys) ? FromAccessPoint(found, AccessPoint.FirstMessage()) : null;
        Soon(EventPacket(AnsweredWith, Success, 0, 0, found.Address, [1, 8, 0x82, 0x84, 0x8B, 0x96, 0x0C, 0x12, 0x18, 0x24]), EventKind);
        if (KeysBeforeLink)
        {
            Soon(first, DataKind);
        }

        if (EndsJoinBeforeLink)
        {
            Soon(EventPacket(JoinEnded, Success, 0, 0, found.Address, []), EventKind);
        }

        Soon(EventPacket(Link, Success, 0, 1, found.Address, []), EventKind);
        if (wrong && DropsAfterLink)
        {
            // Two: an access point that no longer knows the station.
            Soon(EventPacket(DeauthenticatedByThem, Success, 2, 0, found.Address, []), EventKind);
            Soon(EventPacket(Link, Success, 2, 0, found.Address, []), EventKind);
        }

        if (wrong && LosesAccessPoint)
        {
            // One: the access point's beacons are heard no more.
            Soon(EventPacket(Link, Success, 1, 0, found.Address, []), EventKind);
        }

        Soon(EventPacket(Associated, Success, 0, 0, found.Address, []), EventKind);
        Soon(EventPacket(Joining, Success, 0, 0, found.Address, []), EventKind);
        if (!EndsJoinBeforeLink)
        {
            Soon(EventPacket(JoinEnded, Success, 0, 0, found.Address, []), EventKind);
        }

        Soon(EventPacket(Trace, Success, 0, 0, Address, new byte[24]), EventKind);
        Soon(EventPacket(Trace, Success, 0, 0, Address, new byte[24]), EventKind);

        byte[] someone = [0x02, 0x1A, 0x2B, 0x3C, 0x4D, 0x99];
        for (int i = 0; i < PacketsBeforeKeys; i++)
        {
            Soon(Packet(0x0800, new byte[46], someone, Address), DataKind);
        }

        if (StrangerSendsKeyMessage && first is not null)
        {
            // The access point's own first message, as it would come from another address.
            int carried = 4 + (WordsBeforePacket * 4) + 14;
            Soon(Packet(KeyPacket, first.AsSpan(carried).ToArray(), someone, Address), DataKind);
        }

        if (!KeysBeforeLink)
        {
            Soon(first, DataKind);
        }

        _awaitsAnswer = first is not null;
        _unansweredReads = 0;
        _sends = 0;
        _isOpen = open;
        if (open)
        {
            Broadcasts(found);
        }

        return 0;
    }

    /// <summary>The element the firmware asks the access point with: the host's, or one of its own making, which says one thing more of what the station can do.</summary>
    private byte[] AskedElement()
    {
        byte[] asked = (byte[])_element.Clone();
        if (AsksWithOwnElement && asked.Length >= 2)
        {
            asked[asked.Length - 2] |= 0x0C;
        }

        return asked;
    }

    /// <summary>What the firmware says of the association: the lengths of what it asked with and of the answer, and flags.</summary>
    private int AssociationInfo(byte[] answer)
    {
        if (JoinedTo is null || answer.Length < 12)
        {
            return JoinedTo is null ? NotAssociated : BadArgument;
        }

        // The length of what it asked with counts four bytes that come before the elements.
        Bytes(KeepsNoRequest ? 0 : (uint)(4 + RequestElements().Length)).CopyTo(answer, 0);
        Bytes(6 + 8).CopyTo(answer, 4);
        return 0;
    }

    /// <summary>The elements of the request: the network's name, the rates, the security, and what the station can do besides.</summary>
    private byte[] RequestElements()
    {
        ModelNetwork? on = JoinedTo;
        if (on is null)
        {
            return [];
        }

        List<byte> elements = [0, (byte)on.Name.Length];
        elements.AddRange(on.Name);
        elements.AddRange(new byte[] { 1, 4, 0x82, 0x84, 0x8B, 0x96 });
        elements.AddRange(AskedElement());
        elements.AddRange(new byte[] { 127, 8, 0, 0, 0, 0, 0, 0, 0, 0x40 });
        return elements.ToArray();
    }

    /// <summary>The host gives a key: 164 bytes, as the watch's own kernel fills them.</summary>
    private int TakeKey(ReadOnlySpan<byte> key)
    {
        ModelNetwork? on = JoinedTo;
        if (key.Length != 164 || on is null)
        {
            _ledger.Violation($"wifi firmware: a key of {key.Length} bytes{(on is null ? " with no access point" : string.Empty)}");
            return on is null ? NotAssociated : BadArgument;
        }

        // The station's last message must have been handed over before a key is: it would go out encrypted with it.
        if (!_lastMessageTaken)
        {
            _ledger.Violation("wifi firmware: a key given before the station's last message of the exchange of keys");
        }

        uint index = Load(key, 0);
        int length = (int)Load(key, 4);
        bool forOne = key.Slice(156, 6).SequenceEqual(on.Address);
        bool forAll = key.Slice(156, 6).SequenceEqual(new byte[6]);
        bool filled = length == 16 && Load(key, 112) == 4 && Load(key, 116) == 0 && Load(key, 132) == 1 && (forOne || forAll);
        for (int i = 8 + 16; i < 112 && filled; i++)
        {
            filled = key[i] == 0;
        }

        if (!filled)
        {
            _ledger.Violation($"wifi firmware: a key of {length} bytes for cipher {Load(key, 112)}, flags {Load(key, 116):X}, count kept {Load(key, 132)}, which is not as the watch's own kernel gives one");
            return BadArgument;
        }

        if (RefusesKeys || (RefusesBroadcastKey && forAll))
        {
            return BadArgument;
        }

        KeysGiven.Add(key.ToArray());
        ReadOnlySpan<byte> bytes = key.Slice(8, 16);
        if (forOne)
        {
            // The key of what is sent to the station: number 0, a count that starts at 0.
            _pairwiseIn = index == 0 && bytes.SequenceEqual(AccessPoint.TemporalKey) && Load(key, 140) == 0 && (key[144] | key[145]) == 0;
        }
        else
        {
            // The key of what is broadcast: the access point's own number, and where it is in its count.
            byte[] sequence = AccessPoint.GroupSequence;
            uint high = ((uint)sequence[5] << 24) | ((uint)sequence[4] << 16) | ((uint)sequence[3] << 8) | sequence[2];
            _groupIn = index == (uint)AccessPoint.GroupIndex && bytes.SequenceEqual(AccessPoint.GroupKey) && Load(key, 140) == high && key[144] == sequence[0] && key[145] == sequence[1];
        }

        if (forAll && _trafficSent && _groupIn)
        {
            BroadcastKeysChanged++;
        }

        if (_pairwiseIn && _groupIn && !_trafficSent)
        {
            Broadcasts(on);
        }

        return 0;
    }

    /// <summary>What the network broadcasts reaches the host once both keys are the access point's: questions about addresses and packets of the internet's two kinds.</summary>
    private void Broadcasts(ModelNetwork on)
    {
        _trafficSent = true;
        byte[] everyone = [0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF];
        byte[] someone = [0x02, 0x1A, 0x2B, 0x3C, 0x4D, 0x99];
        ushort[] types = [0x0806, 0x0800, 0x86DD, 0x0800, 0x0806, 0x0800, 0x88CC];
        for (int i = 0; i < Traffic; i++)
        {
            Soon(Packet(types[i % types.Length], new byte[46], someone, everyone), DataKind);
        }

        if (DropsAfterKeys && (OnlyWrongWith < 0 || on.Address[5] == OnlyWrongWith))
        {
            Soon(EventPacket(DeauthenticatedByThem, Success, 2, 0, on.Address, []), EventKind);
            Soon(EventPacket(Link, Success, 2, 0, on.Address, []), EventKind);
        }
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
