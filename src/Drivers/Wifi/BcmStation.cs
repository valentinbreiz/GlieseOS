using System;
using System.Collections.Generic;
using System.Text;
using GlieseOS.Drivers.Sdio;
using GlieseOS.Drivers.Wifi.Wpa;

namespace GlieseOS.Drivers.Wifi;

/// <summary>
/// The chip as a station: what its firmware is asked once it runs, so that it looks for
/// networks and joins one. The firmware is told which of its events the host wants, its
/// radio is brought up, and a scan is ordered; the networks come back one an event. A join
/// is the network's security set in the firmware, an order that names an access point, and
/// then the exchange of keys with that access point, which this host does itself
/// (<see cref="WpaHandshake"/>): the firmware carries its messages and takes the keys.
/// <para>
/// Nothing waits for an interrupt: the chip is asked for frames until what is waited for
/// came or its time is up. The firmware's events come as packets among the network's own.
/// Of the network's, the messages of the exchange of keys are read here. The others are
/// counted during a join, and handed over once it is done to whoever serves the station
/// (<see cref="Serve"/>), which it must be from then on, a hundred times a second or so. A
/// scan ordered while the station is on a network serves it too.
/// </para>
/// <para>
/// All of it is for one thread at a time: nothing here takes a lock.
/// </para>
/// </summary>
internal sealed class BcmStation
{
    /// <summary>The command that brings the firmware's radio up.</summary>
    private const uint BringUp = 2;

    /// <summary>What the firmware says of a variable or a command it does not have.</summary>
    private const int NotSupported = -23;

    /// <summary>
    /// The firmware's mask of the events it sends: four bytes (a version, what to do with
    /// the mask, its length, and how much of it a host reads), then a bit an event.
    /// </summary>
    private const string MaskVariable = "event_msgs_ext";
    private const int MaskHeaderLength = 4;
    private const int MaskLength = (BcmEvent.EventCount + 7) / 8;
    private const byte MaskVersion = 1;
    private const byte ReplaceMask = 3;
    private const int MaskCommandAt = 1;
    private const int MaskLengthAt = 2;
    private const int MaskAnswerLength = 256;

    /// <summary>What the firmware says it can do, words with spaces between, and the length of the buffer it is asked in.</summary>
    private const string CapabilitiesVariable = "cap";
    private const int CapabilitiesLength = 1024;

    /// <summary>The country the firmware keeps to: its name twice, four bytes each, with a revision between.</summary>
    private const string CountryVariable = "country";
    private const int CountryLength = 12;
    private const int CountryCodeAt = 8;
    private const int CountryRevisionAt = 4;

    /// <summary>The answer to the version of scans: a version, a length, then the version asked for.</summary>
    private const int ScanVersionLength = 6;
    private const int ScanVersionAt = 4;
    private const int ShortAnswerLength = 64;

    /// <summary>How long a scan is given, and how often the chip is asked for frames.</summary>
    private const uint ScanWaitMicroseconds = 12000000;
    private const uint ScanStepMicroseconds = 2000;

    /// <summary>
    /// How long a link is waited for once the firmware was asked to join, how long the
    /// access point's keys are, how long the network is listened to once they are in, and
    /// how long the firmware is given to say all it has to after a join is left.
    /// </summary>
    private const uint LinkWaitMicroseconds = 10000000;
    private const uint KeysWaitMicroseconds = 8000000;
    private const uint ListenMicroseconds = 3000000;
    private const uint QuietMicroseconds = 100000;
    private const uint JoinStepMicroseconds = 2000;

    /// <summary>How long the firmware is given to take a packet, and to send the last message before it is given keys when it does not hold them back itself.</summary>
    private const uint SendWaitMicroseconds = 500000;
    private const uint LastMessageMicroseconds = 50000;

    /// <summary>How many access points of the network's name are tried, the strongest first.</summary>
    private const int MostTries = 3;

    /// <summary>How many access points that were left are remembered, for what the firmware still says of them.</summary>
    private const int MostLeftBehind = 8;

    /// <summary>The reason a station gives an access point it leaves of itself.</summary>
    private const uint Leaving = 3;

    /// <summary>The types of the network's packets that are counted by name.</summary>
    private const ushort AddressQuestion = 0x0806;
    private const ushort Internet = 0x0800;
    private const ushort NewerInternet = 0x86DD;

    /// <summary>How many events of a join are named in its trace.</summary>
    private const int MostEventsNamed = 9;

    /// <summary>The events asked for besides a scan's: the ones that say how a join goes.</summary>
    private static readonly uint[] s_joinEvents =
    [
        BcmEvent.JoinEnded,
        BcmEvent.Joining,
        BcmEvent.Authenticated,
        BcmEvent.Deauthenticated,
        BcmEvent.DeauthenticatedByThem,
        BcmEvent.Associated,
        BcmEvent.Disassociated,
        BcmEvent.DisassociatedByThem,
        BcmEvent.Link,
        BcmEvent.Pruned,
        BcmEvent.FirmwareKeys,
    ];

    private readonly BcmFrames _frames;
    private readonly BcmControl _control;
    private readonly IDelay _delay;
    private readonly IDriverLog _log;
    private readonly Func<long>? _clock;
    private readonly List<byte[]> _keyMessages = [];
    private readonly List<byte[]> _leftBehind = [];

    private ushort _scanNumber;
    private bool _linked;
    private string? _ended;
    private bool _holdsKeys;
    private ulong _stirred;
    private int _eventsNamed;
    private bool _otherSaid;
    private bool _leaving;
    private byte[] _ownAddress = [];
    private PacketTaker? _taker;

    /// <param name="clock">A count that goes on by itself, the faster the better; null where there is none. It only makes a join's number hard to draw twice.</param>
    public BcmStation(BcmFrames frames, BcmControl control, IDelay delay, IDriverLog log, Func<long>? clock = null)
    {
        _frames = frames;
        _control = control;
        _delay = delay;
        _log = log;
        _clock = clock;
    }

    /// <summary>Whether the firmware's radio was brought up.</summary>
    public bool IsUp { get; private set; }

    /// <summary>The layout of a scan's order the firmware takes: 2 or 3, or <see cref="BcmScan.FirstLayout"/>.</summary>
    public int ScanVersion { get; private set; }

    /// <summary>What the firmware says it can do, as it says it; empty when it did not.</summary>
    public string Capabilities { get; private set; } = string.Empty;

    /// <summary>The country the firmware keeps to and its revision there; empty when it did not say.</summary>
    public string Country { get; private set; } = string.Empty;

    /// <summary>The networks the last scan found, the strongest first. Another scan makes another list: who shows this one keeps it.</summary>
    public List<WifiNetwork> Networks { get; private set; } = [];

    /// <summary>Whether a scan was run to its end, and how it ended when it did not.</summary>
    public bool Scanned { get; private set; }

    public string? ScanFailure { get; private set; }

    /// <summary>How long the last scan waited, not counting the time the bus took.</summary>
    public uint ScanMilliseconds { get; private set; }

    /// <summary>The events read, the ones among them of a scan, the packets with an event's type that did not check, and the packets that were no event.</summary>
    public int Events { get; private set; }

    public int ScanEvents { get; private set; }

    public int BadEvents { get; private set; }

    public int OtherPackets { get; private set; }

    /// <summary>What the last event or result that did not check failed on; empty when all did.</summary>
    public string LastBad { get; private set; } = string.Empty;

    /// <summary>
    /// Whether an access point turned the last join down over its passphrase: it sent its first
    /// message and never its keys, though each was answered.
    /// </summary>
    public bool PassphraseRefused { get; private set; }

    /// <summary>How far the last join got, and why it went no further; null when it went all the way or none was tried.</summary>
    public WifiJoinStep JoinStep { get; private set; }

    public string? JoinFailure { get; private set; }

    /// <summary>Whether the station is on a network with its keys in, and nothing ended it since.</summary>
    public bool IsOn => JoinStep == WifiJoinStep.Joined && JoinFailure is null;

    /// <summary>Whether a packet can be sent now: the station is on a network and the firmware has room.</summary>
    public bool CanSend => IsOn && _frames.CanSendData;

    /// <summary>The network's packets sent, the ones the bus did not take, and the ones handed over.</summary>
    public int PacketsSent { get; private set; }

    public int PacketsLost { get; private set; }

    public int PacketsHanded { get; private set; }

    /// <summary>The access point the last join asked for, how many were tried, and how long the link took, not counting the time the bus took.</summary>
    public WifiNetwork? JoinTarget { get; private set; }

    public int JoinTries { get; private set; }

    public uint LinkMilliseconds { get; private set; }

    /// <summary>The events of the last try, each as its number and how it went.</summary>
    public string JoinEvents { get; private set; } = string.Empty;

    /// <summary>The layout of a join's order the firmware takes, and the version of its own it follows from; empty when the firmware did not say.</summary>
    public int JoinLayout { get; private set; }

    public string FirmwareOwnVersion { get; private set; } = string.Empty;

    /// <summary>The exchange of keys of the last try, the messages sent in it, and whether the firmware opened the port after it.</summary>
    public WpaHandshake? Handshake { get; private set; }

    public int KeyMessagesSent { get; private set; }

    public bool PortIsOpen { get; private set; }

    /// <summary>The network's packets that came once the keys were in, and the ones among them that ask who has an address, and of each of the internet's two kinds.</summary>
    public int PacketsAfterKeys { get; private set; }

    public int AddressQuestions { get; private set; }

    public int InternetPackets { get; private set; }

    public int NewerInternetPackets { get; private set; }

    /// <summary>How strong the firmware hears the access point it joined, in dBm; 0 when it did not say.</summary>
    public int LinkSignal { get; private set; }

    /// <summary>Whether the firmware names a capability, a whole word of what it says it can do.</summary>
    public bool Can(string capability)
    {
        return $" {Capabilities} ".Contains($" {capability} ", StringComparison.Ordinal);
    }

    /// <summary>Tells the firmware which events to send, brings its radio up and asks what it takes and can do.</summary>
    /// <returns>Null once the radio is up, else the step that did not pass.</returns>
    public string? Start()
    {
        // The mask is read and written back with the events this driver reads added, as the
        // watch's own kernel does: what the firmware sends of itself stays.
        _log.Stage("wl: events");
        byte[] mask = new byte[MaskAnswerLength];
        byte[] asked = new byte[MaskHeaderLength + MaskLength];
        asked[0] = MaskVersion;
        asked[MaskLengthAt] = MaskLength;
        string? failure = _control.Get(MaskVariable, asked, mask);
        if (failure is not null)
        {
            return failure;
        }

        // A mask of another version or length is said and taken as it came, as the watch's
        // own kernel takes it.
        if (mask[0] != MaskVersion || mask[MaskLengthAt] != MaskLength)
        {
            _log.Stage($"wl: events' mask reads {mask[0]:X} {mask[MaskLengthAt]:X}");
        }

        mask.AsSpan(MaskHeaderLength, MaskLength).CopyTo(asked.AsSpan(MaskHeaderLength));
        asked[MaskCommandAt] = ReplaceMask;
        asked[MaskLengthAt] = MaskLength;
        asked[MaskHeaderLength + ((int)BcmEvent.ScanResult / 8)] |= (byte)(1 << ((int)BcmEvent.ScanResult % 8));
        for (int i = 0; i < s_joinEvents.Length; i++)
        {
            asked[MaskHeaderLength + ((int)s_joinEvents[i] / 8)] |= (byte)(1 << ((int)s_joinEvents[i] % 8));
        }

        failure = _control.Set(MaskVariable, asked);
        if (failure is not null)
        {
            return failure;
        }

        _log.Stage("wl: up");
        failure = _control.Order(BringUp, "up", [0, 0, 0, 0]);
        if (failure is not null)
        {
            return failure;
        }

        IsUp = true;

        // A firmware that does not know the question takes the first layout. Another
        // refusal is said, and the first layout tried, as the watch's own kernel goes on.
        byte[] answer = new byte[ShortAnswerLength];
        failure = _control.Get(BcmScan.VersionVariable, answer);
        if (failure is null)
        {
            int version = answer[ScanVersionAt] | (answer[ScanVersionAt + 1] << 8);
            if (version != BcmScan.SecondVersion && version != BcmScan.ThirdVersion)
            {
                return $"scans of version {version} are not known";
            }

            ScanVersion = version;
        }
        else if (_control.LastRefusal != NotSupported)
        {
            _log.Stage($"wl: {failure}");
        }

        // Neither of the next two stops anything: what the firmware can do and the country
        // it keeps to are read to be said.
        byte[] capabilities = new byte[CapabilitiesLength];
        failure = _control.Get(CapabilitiesVariable, capabilities);
        if (failure is null)
        {
            Capabilities = Text(capabilities, capabilities.Length);
        }
        else
        {
            _log.Stage($"wl: {failure}");
        }

        Array.Clear(answer);
        failure = _control.Get(CountryVariable, answer);
        if (failure is null)
        {
            int revision = answer[CountryRevisionAt] | (answer[CountryRevisionAt + 1] << 8) | (answer[CountryRevisionAt + 2] << 16) | (answer[CountryRevisionAt + 3] << 24);
            Country = $"{Text(answer.AsSpan(CountryCodeAt), CountryLength - CountryCodeAt)}/{revision}";
        }
        else
        {
            _log.Stage($"wl: {failure}");
        }

        _log.Stage($"wl: scans v{ScanVersion}, country {Country}, {Capabilities.Length} of caps");
        return null;
    }

    /// <summary>
    /// Orders a scan of every channel and reads the networks until the firmware says it is over.
    /// A station that is on a network stays on it: its packets are handed over and the access
    /// point's messages about keys are answered between two results.
    /// </summary>
    /// <param name="taker">Whom the network's packets are for, null when the station is on none.</param>
    /// <param name="between">Called after each look at the chip, to send what waits. Null for nothing.</param>
    /// <returns>Null once the scan ended by itself, else what stopped it. The networks found until then are kept either way.</returns>
    public string? Scan(PacketTaker? taker = null, Action? between = null)
    {
        Networks = [];
        Scanned = false;
        ScanMilliseconds = 0;
        ushort number = _scanNumber;
        _log.Stage($"scan: asking, layout {ScanVersion}");
        string? failure = _control.Set(BcmScan.Variable, BcmScan.Order(ScanVersion, number));
        if (failure is not null)
        {
            ScanFailure = failure;
            return failure;
        }

        _taker = taker;
        uint waited = 0;
        bool over = false;
        while (!over && failure is null && waited < ScanWaitMicroseconds)
        {
            SdioStatus status = _frames.Poll();
            if (status != SdioStatus.Done)
            {
                failure = $"the chip's frames failed ({status})";
                break;
            }

            for (byte[]? packet = _frames.TakePacket(); packet is not null && !over; packet = _frames.TakePacket())
            {
                over = Take(packet, number, ref failure);
            }

            if (IsOn && JoinTarget is WifiNetwork on)
            {
                JoinFailure = AnswerKeyMessages(Handshake, on, _ownAddress);
                between?.Invoke();
            }

            if (!over)
            {
                waited += _delay.Pause(ScanStepMicroseconds);
            }
        }

        _taker = null;

        // The next scan has another number, so that a late result of this one is not taken for its own.
        _scanNumber++;
        ScanMilliseconds = waited / 1000;
        if (failure is null && !over)
        {
            failure = _frames.FirmwareHasStopped ? "the firmware stopped during the scan" : $"the scan was not over after {ScanMilliseconds} ms";
        }

        SortBySignal();
        Scanned = failure is null;
        ScanFailure = failure;
        _log.Stage($"scan: {Networks.Count} networks, {ScanMilliseconds} ms, {ScanEvents} results");
        if (BadEvents != 0)
        {
            _log.Stage($"scan: {BadEvents} did not check ({LastBad})");
        }

        return failure;
    }

    /// <summary>
    /// Joins the network the watch was told, on the access point the last scan heard best,
    /// then on the next when that one does not take it: the firmware is asked for the link,
    /// the keys are exchanged with the access point and given to the chip, and the network
    /// is listened to for a moment.
    /// </summary>
    /// <param name="ownAddress">The address the firmware has on a network.</param>
    /// <returns>Null once the keys are in and the access point kept the station, else why not.</returns>
    public string? Join(WifiKnownNetwork known, byte[] ownAddress)
    {
        // The firmware is on one access point at a time: the one an earlier join left it on is left first.
        LeaveNetwork();
        JoinStep = WifiJoinStep.NotHeard;
        JoinTries = 0;
        KeyMessagesSent = 0;
        PacketsSent = 0;
        PacketsLost = 0;
        PacketsHanded = 0;
        _ownAddress = ownAddress;

        // Only WPA2 with a passphrase is joined, on an access point that also takes it, and an
        // open network: one that asks for nothing under the name of one known with a passphrase
        // is another's, and is not joined.
        List<WifiNetwork> heard = [];
        string other = string.Empty;
        for (int i = 0; i < Networks.Count; i++)
        {
            WifiNetwork network = Networks[i];
            if (!network.NameBytes.AsSpan().SequenceEqual(known.Name))
            {
                continue;
            }

            if (known.IsOpen ? network.Security == WifiSecurity.Open : network.Security is WifiSecurity.Wpa2 or WifiSecurity.Wpa2OrWpa3)
            {
                heard.Add(network);
            }
            else
            {
                other = network.SecurityText;
            }
        }

        string? failure = heard.Count != 0 ? null
            : other.Length == 0 ? "the network to join was not heard"
            : known.IsOpen ? $"the network to join is {other}, and was known as open"
            : $"the network to join is {other}, which is not joined yet";
        if (failure is null)
        {
            JoinStep = WifiJoinStep.Refused;
            failure = Prepare();
        }

        if (failure is not null)
        {
            JoinFailure = failure;
            return failure;
        }

        // The network's key is the same for each of its access points.
        byte[]? master = null;
        if (!known.IsOpen)
        {
            _log.Stage("key: the network's key");
            master = known.Key();
        }

        int tries = Math.Min(heard.Count, MostTries);
        for (int i = 0; i < tries; i++)
        {
            JoinTries = i + 1;
            failure = JoinOne(heard[i], master, ownAddress);
            if (failure is null)
            {
                break;
            }

            // An access point that was asked is left before the next is: the firmware is on one at a time.
            if (JoinStep >= WifiJoinStep.Asked)
            {
                Leave(heard[i]);
            }

            if (i + 1 < tries)
            {
                _log.Stage($"join: {failure}");
            }
        }

        JoinFailure = failure;
        return failure;
    }

    /// <summary>Has the station on no network: the one it is on is left, and what a join that failed said is forgotten.</summary>
    public void LeaveNetwork()
    {
        if (JoinStep == WifiJoinStep.Joined && JoinTarget is not null)
        {
            Leave(JoinTarget);
        }

        JoinStep = WifiJoinStep.NotTried;
        JoinFailure = null;
        JoinTarget = null;
        Handshake = null;
        PortIsOpen = false;
        PassphraseRefused = false;
    }

    /// <summary>
    /// One pass over the network the station is on: the packets that came are handed over,
    /// the access point's messages about keys are answered, and an end of the join is seen.
    /// </summary>
    /// <param name="taker">Whom the network's packets are for.</param>
    /// <returns>Null while the station is on the network, else what ended it, which <see cref="JoinFailure"/> keeps.</returns>
    public string? Serve(PacketTaker taker)
    {
        WifiNetwork? network = JoinTarget;
        if (!IsOn || network is null)
        {
            return JoinFailure ?? "on no network";
        }

        _taker = taker;
        string? failure = Pump() ?? AnswerKeyMessages(Handshake, network, _ownAddress);
        _taker = null;
        if (_ended is not null)
        {
            JoinStep = WifiJoinStep.Left;
            failure = _ended;
        }

        JoinFailure = failure;
        return failure;
    }

    /// <summary>Sends a packet on the network. <see cref="CanSend"/> said there is room for it.</summary>
    /// <param name="packet">The packet, from the address it goes to up to its last byte.</param>
    /// <returns>Whether the chip took it. One it did not take is lost, as a network may lose any.</returns>
    public bool Send(ReadOnlySpan<byte> packet)
    {
        if (!CanSend || _frames.SendData(BcmPacket.ToSend(packet)) != SdioStatus.Done)
        {
            PacketsLost++;
            return false;
        }

        PacketsSent++;
        return true;
    }

    /// <summary>What is asked of the firmware once, before any join.</summary>
    private string? Prepare()
    {
        // Which layout of the order: from the version of its own the firmware gives. One
        // that does not say takes the first, as the watch's own kernel goes on.
        byte[] version = new byte[ShortAnswerLength];
        string? unread = _control.Get(BcmJoin.VersionVariable, version);
        if (unread is null)
        {
            JoinLayout = BcmJoin.LayoutFor(version);
            FirmwareOwnVersion = BcmJoin.VersionText(version);
        }
        else
        {
            _log.Stage($"wl: {unread}");
        }

        _log.Stage($"wl: joins in layout {JoinLayout}, own version {FirmwareOwnVersion}");

        // A network with an access point, which the watch's own kernel says before anything else.
        string? failure = _control.Order(BcmJoin.SetInfrastructure, "infra", BcmJoin.Number(1));
        if (failure is not null)
        {
            return failure;
        }

        // These three are this driver's own choices, and a firmware that refuses one is
        // only said: the radio always listening, since nothing wakes the chip yet; no move
        // to another access point by itself, since a move needs keys exchanged again; and
        // keys held back until the last message of the exchange has left.
        Say(_control.Order(BcmJoin.SetPowerSave, "pm", BcmJoin.Number(0)));
        Say(_control.Set(BcmJoin.RoamingOffVariable, BcmJoin.Number(1)));
        string? notHeld = _control.Set(BcmJoin.KeyAfterLastMessageVariable, BcmJoin.Number(1));
        _holdsKeys = notHeld is null;
        Say(notHeld);
        return null;
    }

    /// <summary>One try: an access point asked for, its link waited for, the keys exchanged and given to the chip.</summary>
    /// <param name="master">The network's key, null for an open network, which has none and no exchange.</param>
    private string? JoinOne(WifiNetwork network, byte[]? master, byte[] ownAddress)
    {
        JoinTarget = network;
        JoinStep = WifiJoinStep.Refused;
        JoinEvents = string.Empty;
        _eventsNamed = 0;
        _otherSaid = false;
        _linked = false;
        _ended = null;
        _keyMessages.Clear();
        Handshake = null;
        _log.Stage($"join: channel {network.Channel}, {network.Signal} dBm");
        byte[] theirs = RsnElement.In(network.Elements).ToArray();
        byte[] ours = [];
        if (master is not null)
        {
            byte[]? element = RsnElement.Ours(theirs, out string why);
            if (element is null)
            {
                return $"not joined: {why}";
            }

            ours = element;
        }

        // The security, in the order the watch's own kernel sets it, each a stop when refused.
        string? failure = Set(BcmJoin.KeyManagementVariable, master is null ? BcmJoin.NoKeyManagement : BcmJoin.Wpa2Either)
            ?? Set(BcmJoin.AuthenticationVariable, BcmJoin.OpenAuthentication)
            ?? Set(BcmJoin.CiphersVariable, master is null ? BcmJoin.NoCipher : BcmJoin.AesCipher);
        if (failure is not null)
        {
            return failure;
        }

        // This station does not protect frames of management: a firmware that has it on is told so, and one that does not know the question goes on.
        byte[] answer = new byte[ShortAnswerLength];
        string? unread = _control.Get(BcmJoin.ProtectionVariable, answer);
        if (unread is not null)
        {
            _log.Stage($"wl: {unread}");
        }
        else if (BcmJoin.Load32(answer, 0) != 0)
        {
            Say(_control.Set(BcmJoin.ProtectionVariable, BcmJoin.Number(0)));
        }

        // An open network is asked with no element: the one of an earlier join is taken back.
        failure = master is null ? null : Set(BcmJoin.KeyManagementVariable, BcmJoin.Wpa2Passphrase);
        failure = failure ?? _control.Set(BcmJoin.ElementVariable, ours) ?? _control.Set(BcmJoin.Variable, BcmJoin.Order(JoinLayout, network));
        if (failure is not null)
        {
            return failure;
        }

        JoinStep = WifiJoinStep.Asked;
        uint waited = 0;
        while (!_linked && _ended is null && waited < LinkWaitMicroseconds)
        {
            failure = Pump();
            if (failure is not null)
            {
                return failure;
            }

            if (!_linked && _ended is null)
            {
                waited += _delay.Pause(JoinStepMicroseconds);
            }
        }

        LinkMilliseconds = waited / 1000;
        _log.Stage($"join: {(JoinEvents.Length == 0 ? "no event" : JoinEvents)}, {LinkMilliseconds} ms");
        if (_ended is not null)
        {
            return _ended;
        }

        if (!_linked)
        {
            return _frames.FirmwareHasStopped ? "the firmware stopped during the join" : $"no link after {LinkMilliseconds} ms";
        }

        JoinStep = WifiJoinStep.Linked;
        failure = master is null ? null : ExchangeKeys(network, master, ownAddress, RequestElement(ours) ?? ours, theirs);
        if (failure is not null)
        {
            return failure;
        }

        JoinStep = WifiJoinStep.Joined;
        return Listen(network, ownAddress);
    }

    /// <summary>The exchange of keys with the access point, and the keys given to the chip.</summary>
    /// <param name="sent">The element the firmware asked the access point with.</param>
    /// <param name="theirs">The element the access point's beacon says its security in.</param>
    private string? ExchangeKeys(WifiNetwork network, byte[] master, byte[] ownAddress, byte[] sent, byte[] theirs)
    {
        WpaHandshake handshake = new(master, ownAddress, network.Address, sent, theirs, Nonce(ownAddress, network));
        Handshake = handshake;
        KeyMessagesSent = 0;
        bool keysIn = false;
        uint waited = 0;
        string? failure = null;
        while (!keysIn && failure is null && _ended is null && handshake.Step != WpaStep.Failed && waited < KeysWaitMicroseconds)
        {
            failure = AnswerKeyMessages(handshake, network, ownAddress);
            if (failure is null && handshake.HasNewKeys)
            {
                failure = GiveKeys(handshake, network);
                keysIn = failure is null;
            }

            if (failure is null && !keysIn)
            {
                failure = Pump();
                if (_keyMessages.Count == 0)
                {
                    waited += _delay.Pause(JoinStepMicroseconds);
                }
            }
        }

        string passedOver = handshake.PassedOver == 0 ? string.Empty : $", {handshake.PassedOver} passed over ({handshake.LastPassedOver})";
        _log.Stage($"key: {handshake.Firsts} first, {handshake.Thirds} third, {KeyMessagesSent} sent{passedOver}");
        if (keysIn)
        {
            _log.Stage($"key: in, broadcast key {handshake.GroupIndex}, port {(PortIsOpen ? "open" : "not opened")}");
        }

        if (failure is not null)
        {
            return failure;
        }

        if (handshake.Step == WpaStep.Failed)
        {
            return handshake.Failure;
        }

        // An access point that sends its first message and never its keys did not find the
        // station's check to be its own: the passphrase is not the network's.
        PassphraseRefused = !keysIn && handshake.Firsts != 0 && handshake.Thirds == 0 && handshake.PassedOver == 0;
        string hint = PassphraseRefused ? ": is the passphrase the network's?" : string.Empty;
        if (_ended is not null)
        {
            return $"{_ended}{hint}";
        }

        return keysIn ? null : $"no keys after {waited / 1000} ms{hint}";
    }

    /// <summary>Gives the exchange each message that came, and sends what it answers.</summary>
    /// <param name="handshake">The exchange, null on an open network, which has none: a message about keys is then nobody's.</param>
    private string? AnswerKeyMessages(WpaHandshake? handshake, WifiNetwork network, byte[] ownAddress)
    {
        if (handshake is null)
        {
            _keyMessages.Clear();
            return null;
        }

        while (_keyMessages.Count > 0)
        {
            byte[] message = _keyMessages[0];
            _keyMessages.RemoveAt(0);
            byte[]? answer = handshake.Take(message);
            if (answer is null)
            {
                continue;
            }

            // A new broadcast key is in before it is answered: the access point may broadcast with it from the answer on.
            if (handshake.HasNewGroupKey)
            {
                string? refused = GiveGroupKey(handshake);
                if (refused is not null)
                {
                    return refused;
                }

                handshake.KeysGiven();
            }

            // The firmware says in its frames how many it takes: it is asked until it takes a packet.
            uint waited = 0;
            while (!_frames.CanSendData && waited < SendWaitMicroseconds)
            {
                string? failure = Pump();
                if (failure is not null)
                {
                    return failure;
                }

                waited += _delay.Pause(JoinStepMicroseconds);
            }

            if (!_frames.CanSendData)
            {
                return "the firmware takes no packet";
            }

            SdioStatus status = _frames.SendData(BcmPacket.ToSend(network.Address, ownAddress, EapolKey.PacketType, BcmPacket.ControlPriority, answer));
            if (status != SdioStatus.Done)
            {
                return $"a message of the keys' exchange was not sent ({status})";
            }

            KeyMessagesSent++;
        }

        return null;
    }

    /// <summary>Gives the chip the keys the exchange gave, and has the firmware open the port.</summary>
    private string? GiveKeys(WpaHandshake handshake, WifiNetwork network)
    {
        // The last message must leave before the key it would otherwise be encrypted with
        // is in: a firmware that does not hold keys back itself is given the time to send it.
        if (!_holdsKeys)
        {
            _delay.Wait(LastMessageMicroseconds);
        }

        // The key of what is sent to this station first, then the one of what is broadcast,
        // then the ciphers read and written back with AES among them, as the watch's own kernel does.
        string? failure = _control.Set(BcmJoin.KeyVariable, BcmJoin.Key(0, handshake.PairwiseKey, network.Address, new byte[WpaHandshake.SequenceLength]));
        if (failure is not null)
        {
            return $"the station's key, {failure}";
        }

        failure = GiveGroupKey(handshake);
        if (failure is not null)
        {
            return failure;
        }

        byte[] answer = new byte[ShortAnswerLength];
        failure ??= _control.Get(BcmJoin.CiphersVariable, answer);
        failure ??= Set(BcmJoin.CiphersVariable, BcmJoin.Load32(answer, 0) | BcmJoin.AesCipher);
        if (failure is not null)
        {
            return failure;
        }

        handshake.KeysGiven();

        // The watch's own system then has the firmware let the network's packets through.
        string? closed = _control.Order(BcmJoin.OpenPort, "port", network.Address);
        PortIsOpen = closed is null;
        Say(closed);
        return null;
    }

    /// <summary>Gives the chip the key of what the access point broadcasts.</summary>
    private string? GiveGroupKey(WpaHandshake handshake)
    {
        string? failure = _control.Set(BcmJoin.KeyVariable, BcmJoin.Key(handshake.GroupIndex, handshake.GroupKey, default, handshake.GroupSequence));
        return failure is null ? null : $"the broadcast key, {failure}";
    }

    /// <summary>Listens to the network once the keys are in: an access point that did not get the last message sends its keys again or lets the station go, and what the network broadcasts shows the keys decrypt.</summary>
    private string? Listen(WifiNetwork network, byte[] ownAddress)
    {
        PacketsAfterKeys = 0;
        AddressQuestions = 0;
        InternetPackets = 0;
        NewerInternetPackets = 0;
        string? failure = null;
        uint waited = 0;
        while (failure is null && _ended is null && waited < ListenMicroseconds)
        {
            failure = Pump() ?? AnswerKeyMessages(Handshake, network, ownAddress);
            waited += _delay.Pause(JoinStepMicroseconds);
        }

        _log.Stage($"net: {PacketsAfterKeys} packets in {waited / 1000} ms, {AddressQuestions} arp {InternetPackets} ip {NewerInternetPackets} ip6");
        if (failure is not null)
        {
            return failure;
        }

        if (_ended is not null)
        {
            JoinStep = WifiJoinStep.Left;
            return $"{_ended}, after the keys";
        }

        // What the firmware itself says of the link: neither stops anything.
        byte[] answer = new byte[BcmJoin.ValueWithAddressLength];
        string? unread = _control.Ask(BcmJoin.GetSignal, "rssi", answer);
        if (unread is null)
        {
            LinkSignal = (int)BcmJoin.Load32(answer, 0);
        }

        Say(unread);
        Array.Clear(answer);
        unread = _control.Ask(BcmJoin.GetAccessPoint, "bssid", answer.AsSpan(0, BcmPacket.AddressLength));
        if (unread is null && !answer.AsSpan(0, BcmPacket.AddressLength).SequenceEqual(network.Address))
        {
            unread = "the firmware names another access point";
        }

        Say(unread);
        _log.Stage($"join: on, {LinkSignal} dBm");
        return null;
    }

    /// <summary>Leaves the access point a try asked for, and lets the firmware say what it has to about it.</summary>
    private void Leave(WifiNetwork network)
    {
        if (_leftBehind.Count == MostLeftBehind)
        {
            _leftBehind.RemoveAt(0);
        }

        _leftBehind.Add(network.Address);
        Say(_control.Order(BcmJoin.Leave, "leave", BcmJoin.ValueWithAddress(Leaving, network.Address)));

        // What the firmware says of the leaving itself is no part of the try's events.
        _leaving = true;
        uint waited = 0;
        while (waited < QuietMicroseconds && Pump() is null)
        {
            waited += _delay.Pause(JoinStepMicroseconds);
        }

        _leaving = false;
        _keyMessages.Clear();
    }

    /// <summary>The element the firmware asked the access point with, when it is not the one it was given; null when it is, or when the firmware does not say.</summary>
    private byte[]? RequestElement(byte[] ours)
    {
        byte[] answer = new byte[BcmJoin.AssociationLength];
        string? unread = _control.Get(BcmJoin.AssociationVariable, answer);
        int length = unread is null ? BcmJoin.RequestElementsLength(answer) : 0;
        if (unread is null && length != 0)
        {
            Array.Clear(answer);
            unread = _control.Get(BcmJoin.RequestVariable, answer);
        }

        if (unread is not null)
        {
            _log.Stage($"wl: {unread}");
            return null;
        }

        ReadOnlySpan<byte> sent = RsnElement.In(answer.AsSpan(0, length));
        if (sent.IsEmpty)
        {
            _log.Stage($"join: no element in the {length} bytes the firmware asked with");
            return null;
        }

        if (sent.SequenceEqual(ours))
        {
            return null;
        }

        _log.Stage($"join: asked with its own element, {sent.Length} bytes");
        return sent.ToArray();
    }

    /// <summary>Asks the chip for frames and sorts the packets that came.</summary>
    /// <returns>Null, or the failure of the bus.</returns>
    private string? Pump()
    {
        SdioStatus status = _frames.Poll();
        if (status != SdioStatus.Done)
        {
            return $"the chip's frames failed ({status})";
        }

        for (byte[]? content = _frames.TakePacket(); content is not null; content = _frames.TakePacket())
        {
            Stir();
            Sort(content);
        }

        return null;
    }

    /// <summary>One packet from the firmware during a join: an event, a message of the exchange of keys, or a packet of the network's.</summary>
    private void Sort(byte[] content)
    {
        BcmEvent? read = BcmEvent.Read(content, out bool isEvent, out string why);
        if (read is not null)
        {
            Events++;
            TakeJoinEvent(read);
            return;
        }

        if (why.Length != 0)
        {
            BadEvents++;
            LastBad = why;
            return;
        }

        if (!isEvent)
        {
            SortPacket(content);
        }
    }

    /// <summary>A packet that is no event: a message of the exchange of keys, or one of the network's.</summary>
    private void SortPacket(byte[] content)
    {
        ReadOnlySpan<byte> packet = content.AsSpan(BcmPacket.Start(content, out _));
        ushort type = BcmPacket.TypeOf(packet);
        WifiNetwork? target = JoinTarget;
        if (type == EapolKey.PacketType && target is not null && packet.Slice(BcmPacket.SourceAt, BcmPacket.AddressLength).SequenceEqual(target.Address))
        {
            _keyMessages.Add(packet.Slice(BcmPacket.HeaderLength).ToArray());
            return;
        }

        if (JoinStep != WifiJoinStep.Joined)
        {
            // The first packet that came before the keys and is no message of the exchange is said: its type and where it came from.
            OtherPackets++;
            if (!_otherSaid)
            {
                _otherSaid = true;
                ReadOnlySpan<byte> source = packet.Slice(BcmPacket.SourceAt, BcmPacket.AddressLength);
                _log.Stage($"net: {type:X4} from ..{source[3]:X2}:{source[4]:X2}:{source[5]:X2} before the keys");
            }

            return;
        }

        PacketsAfterKeys++;
        switch (type)
        {
            case AddressQuestion:
                AddressQuestions++;
                break;
            case Internet:
                InternetPackets++;
                break;
            case NewerInternet:
                NewerInternetPackets++;
                break;
        }

        if (_taker is not null)
        {
            PacketsHanded++;
            _taker(packet);
        }
    }

    /// <summary>What an event says of the join that runs, as the watch's own kernel reads it.</summary>
    private void TakeJoinEvent(BcmEvent read)
    {
        if (read.Number == BcmEvent.ScanResult || _leaving)
        {
            return;
        }

        // What comes late about an access point that was left says nothing of the one asked for now.
        WifiNetwork? target = JoinTarget;
        for (int i = 0; i < _leftBehind.Count; i++)
        {
            if (read.Address.AsSpan().SequenceEqual(_leftBehind[i]) && (target is null || !read.Address.AsSpan().SequenceEqual(target.Address)))
            {
                return;
            }
        }

        bool up = read.Number == BcmEvent.Link && (read.Flags & BcmEvent.LinkUp) != 0;
        if (_eventsNamed++ < MostEventsNamed)
        {
            string how = read.Number == BcmEvent.Link ? (up ? "+" : "-") : read.Status != 0 || read.Reason != 0 ? $"/{read.Status}/{read.Reason}" : string.Empty;
            JoinEvents = $"{JoinEvents}{(JoinEvents.Length == 0 ? string.Empty : " ")}{read.Number}{how}";
        }

        switch (read.Number)
        {
            case BcmEvent.Link:
                // A link that comes up is the join done; one that goes down ends it, as an access point's goodbye does.
                if (up)
                {
                    _linked = true;
                }
                else
                {
                    _ended ??= $"the link went down (reason {read.Reason})";
                }

                break;
            case BcmEvent.Deauthenticated:
            case BcmEvent.DeauthenticatedByThem:
            case BcmEvent.DisassociatedByThem:
                _ended ??= $"the access point let the station go (reason {read.Reason})";
                break;
            case BcmEvent.JoinEnded:
                // Said well, it says nothing more than the link does.
                if (read.Status != BcmEvent.Success)
                {
                    _ended ??= read.Status == BcmEvent.NoNetwork ? "the firmware did not find the access point" : read.Status == BcmEvent.TimedOut ? "the access point did not answer" : $"the join ended with {read.Status}";
                }

                break;
        }
    }

    /// <summary>
    /// The number this station draws for a join, 32 bytes. The watch has no source of
    /// random numbers driven yet: the number is made of what differs from one join to the
    /// next, the times packets came at among it. It is sent in clear, and the keys do not
    /// depend on its being secret; they do on its not being drawn twice for one access point's number.
    /// </summary>
    private byte[] Nonce(byte[] ownAddress, WifiNetwork network)
    {
        Stir();
        byte[] seed = new byte[8 + (5 * 4)];
        for (int i = 0; i < 8; i++)
        {
            seed[i] = (byte)(_stirred >> (8 * i));
        }

        int[] counts = [_frames.Sent, _frames.Read, Events, (int)ScanMilliseconds, (int)LinkMilliseconds];
        for (int i = 0; i < counts.Length; i++)
        {
            seed[8 + (4 * i)] = (byte)counts[i];
            seed[9 + (4 * i)] = (byte)(counts[i] >> 8);
            seed[10 + (4 * i)] = (byte)(counts[i] >> 16);
            seed[11 + (4 * i)] = (byte)(counts[i] >> 24);
        }

        byte[] about = new byte[2 * BcmPacket.AddressLength];
        ownAddress.CopyTo(about, 0);
        network.Address.CopyTo(about, BcmPacket.AddressLength);
        byte[] nonce = new byte[WpaKeys.NonceLength];
        WpaKeys.Stretch(seed, "Init Counter", about, nonce);
        return nonce;
    }

    /// <summary>Mixes the time into what a join's number is made of.</summary>
    private void Stir()
    {
        _stirred = (_stirred * 6364136223846793005) + 1442695040888963407 + (_clock is null ? 0 : (ulong)_clock());
    }

    private string? Set(string name, uint value)
    {
        return _control.Set(name, BcmJoin.Number(value));
    }

    /// <summary>Says a failure that stops nothing.</summary>
    private void Say(string? failure)
    {
        if (failure is not null)
        {
            _log.Stage($"wl: {failure}");
        }
    }

    /// <summary>Takes one packet from the firmware during a scan.</summary>
    /// <returns>Whether the scan is over.</returns>
    private bool Take(byte[] packet, ushort number, ref string? failure)
    {
        BcmEvent? read = BcmEvent.Read(packet, out bool isEvent, out string why);
        if (read is null)
        {
            if (why.Length != 0)
            {
                BadEvents++;
                LastBad = why;
            }
            else if (!isEvent && IsOn)
            {
                SortPacket(packet);
            }
            else if (!isEvent)
            {
                OtherPackets++;
            }

            return false;
        }

        Events++;
        if (read.Number != BcmEvent.ScanResult)
        {
            if (IsOn)
            {
                TakeJoinEvent(read);
            }

            return false;
        }

        ScanEvents++;
        if (read.Status == BcmEvent.Partial)
        {
            WifiNetwork? network = BcmScan.Network(read.Data, number, out why);
            if (network is not null)
            {
                Keep(network);
            }
            else if (why.Length != 0)
            {
                BadEvents++;
                LastBad = why;
            }

            return false;
        }

        if (read.Status != BcmEvent.Success)
        {
            failure = read.Status == BcmEvent.Aborted ? "the firmware gave the scan up" : $"the scan ended with {read.Status}";
        }

        return true;
    }

    /// <summary>Keeps a network once: an access point heard twice in a scan stays as it was heard best.</summary>
    private void Keep(WifiNetwork network)
    {
        for (int i = 0; i < Networks.Count; i++)
        {
            if (Networks[i].IsSameAs(network))
            {
                if (network.Signal > Networks[i].Signal)
                {
                    Networks[i] = network;
                }

                return;
            }
        }

        Networks.Add(network);
    }

    /// <summary>Puts the networks in order, the strongest first; two as strong stay in the order they were heard.</summary>
    private void SortBySignal()
    {
        for (int i = 1; i < Networks.Count; i++)
        {
            WifiNetwork network = Networks[i];
            int at = i;
            for (; at > 0 && Networks[at - 1].Signal < network.Signal; at--)
            {
                Networks[at] = Networks[at - 1];
            }

            Networks[at] = network;
        }
    }

    /// <summary>The text a buffer starts with, up to its first zero or <paramref name="most"/> bytes, without what a panel cannot show.</summary>
    private static string Text(ReadOnlySpan<byte> bytes, int most)
    {
        StringBuilder text = new();
        for (int i = 0; i < bytes.Length && i < most && bytes[i] != 0; i++)
        {
            char c = (char)bytes[i];
            text.Append(c >= ' ' && c < 0x7F ? c : ' ');
        }

        return text.ToString().Trim();
    }
}
