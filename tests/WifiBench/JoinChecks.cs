using System;
using System.Collections.Generic;
using System.Text;
using GlieseOS.Drivers.Bench.Models;
using GlieseOS.Drivers.Wifi;
using GlieseOS.Drivers.Wifi.Wpa;

namespace GlieseOS.Tests;

/// <summary>
/// The watch joins a network: the drivers against a model of a firmware that is on an
/// access point once told to be, and of an access point that exchanges keys as the standard
/// says one does (<see cref="ModelAccessPoint"/>). The model takes the order and the keys
/// as the watch's own kernel sends them. Whether the watch's firmware and a real access
/// point do is for the watch to say.
/// </summary>
internal static class JoinChecks
{
    /// <summary>The bench's network, as a build is told one.</summary>
    private static readonly WifiKnownNetwork s_known = new(Encoding.ASCII.GetBytes("Bench-Home"), Encoding.ASCII.GetBytes(ModelAccessPoint.BenchPassphrase));

    /// <summary>The stages a join names after the scan's, for the model's firmware and its nearest access point.</summary>
    private static readonly string[] s_stages =
    [
        "wl: joins in layout 1, own version 16.2",
        "key: the network's key",
        "join: channel 11, -48 dBm",
        "join: 87 3 88 16+, 16 ms",
        "key: 1 first, 1 third, 2 sent",
        "key: in, broadcast key 1, port open",
        "net: 6 packets in 3000 ms, 2 arp 3 ip 1 ip6",
        "join: on, -58 dBm",
    ];

    /// <summary>The stages of a join with a passphrase that is not the network's: both access points tried, then what the firmware left in memory.</summary>
    private static readonly string[] s_wrongPassphraseStages =
    [
        "wl: joins in layout 1, own version 16.2",
        "key: the network's key",
        "join: channel 11, -48 dBm",
        "join: 87 3 88 16+, 16 ms",
        "key: 3 first, 0 third, 3 sent",
        "join: the access point let the station go (reason 2): is the passphrase the network's?",
        "join: channel 100, -61 dBm",
        "join: 87 3 88 16+, 16 ms",
        "key: 3 first, 0 third, 3 sent",
        "bcm: frames 48 out 90 in 0 bad",
        "bcm: signals C0 words 40008 lost 0",
        "fw: ran, flags 1 id B0B0CAFE",
        "fw> RTE (SDIO-CDC) 20.27.1.1 (bench) on BCM4381",
        "fw> wl0: Broadcom BCM4381 802.11 Wireless Controller 20.27.1.1",
    ];

    public static void Run()
    {
        OntoTheNetwork();
        Layouts();
        Orders();
        NetworksNotJoined();
        FirmwaresThatRefuse();
        JoinsThatGetNoLink();
        OtherAccessPoint();
        HowThingsCome();
        ExchangesThatFail();
        AfterTheKeys();
        Numbers();
        NetworkFiles();
    }

    /// <summary>A rig whose firmware runs, scanned, and was told to join a network: the bench's unless told another.</summary>
    internal static WifiRig Joined(Action<WifiRig>? setUp, out string? failure, WifiKnownNetwork? known = null, Func<long>? clock = null)
    {
        WifiRig rig = new(clock: clock);
        Check.Null(rig.Bus.Start(), "the bus starts and the card is found");
        Check.Null(rig.Wifi.Start(), "the chip is the watch's");
        setUp?.Invoke(rig);
        Check.Null(rig.Wifi.StartFirmware(WifiRig.Firmware()), "the firmware runs");
        Check.Null(rig.Wifi.LookForNetworks(), "the scan ends");
        failure = rig.Wifi.Join(known ?? s_known);
        return rig;
    }

    private static string Hex(ReadOnlySpan<byte> bytes)
    {
        return Convert.ToHexString(bytes);
    }

    private static WifiKnownNetwork Named(string name)
    {
        return new WifiKnownNetwork(Encoding.ASCII.GetBytes(name), s_known.Passphrase);
    }

    /// <summary>The stages named since the scan's last.</summary>
    internal static List<string> Since(WifiRig rig)
    {
        List<string> lines = rig.Log.Lines;
        int at = lines.Count - 1;
        while (at >= 0 && !lines[at].StartsWith("scan: ", StringComparison.Ordinal))
        {
            at--;
        }

        return lines.GetRange(at + 1, lines.Count - at - 1);
    }

    private static void CheckStages(WifiRig rig, string[] stages)
    {
        List<string> lines = Since(rig);
        Check.Equal(stages.Length, lines.Count, "how many stages the join named");
        for (int i = 0; i < stages.Length && i < lines.Count; i++)
        {
            Check.Equal(stages[i], lines[i], $"stage {i} of the join");
        }
    }

    /// <summary>Checks a join that went all the way: the firmware is on the access point with the access point's keys.</summary>
    internal static void CheckOn(WifiRig rig, string? failure, byte lastAddressByte, string what)
    {
        BcmStation station = rig.Wifi.Station!;
        WifiFirmwareModel firmware = rig.Chip.Firmware;
        Check.Null(failure, what);
        Check.That(station.JoinStep == WifiJoinStep.Joined && rig.Wifi.JoinFailure is null && station.JoinFailure is null, "the join went all the way");
        Check.That(firmware.JoinedTo is not null && firmware.JoinedTo.Address[5] == lastAddressByte && station.JoinTarget is not null && station.JoinTarget.Address[5] == lastAddressByte, $"the firmware is on the access point that ends in {lastAddressByte:X2}");
        Check.That(firmware.KeysAreRight && firmware.KeysGiven.Count == 2, $"it has the access point's two keys, each given once: {firmware.KeysGiven.Count} given");
        Check.That(firmware.AccessPoint.TookSecond && firmware.AccessPoint.TookFourth, "the access point checked the station's two messages");
    }

    private static void OntoTheNetwork()
    {
        Check.Case("A join of the bench's network");
        WifiRig rig = Joined(null, out string? failure);
        BcmStation station = rig.Wifi.Station!;
        WifiFirmwareModel firmware = rig.Chip.Firmware;
        CheckOn(rig, failure, 0x58, "the watch is on the network");
        Check.That(station.JoinTries == 1 && station.JoinTarget!.Channel == 11 && station.JoinTarget.Signal == -48, "on the access point heard best, at the first try");
        Check.Equal(1u, firmware.Infrastructure, "the firmware was told the network has an access point");
        Check.That(firmware.KeyManagement == 0x80 && firmware.Authentication == 0 && firmware.Ciphers == 4, $"its security is WPA2 with a passphrase, open authentication, AES: {firmware.KeyManagement:X} {firmware.Authentication:X} {firmware.Ciphers:X}");
        Check.Equal(2, firmware.CiphersWritten, "the ciphers were written before the join and again after the keys, as the watch's own kernel writes them");
        Check.That(firmware.PowerSave == 0 && firmware.RoamingOff == 1 && firmware.HoldsKeys == 1, "it always listens, does not move to another access point by itself, and holds keys back until the last message left");
        Check.That(firmware.JoinsAsked == 1 && firmware.Leaves == 0, "one join was ordered, and no access point left");
        Check.Equal("87 3 88 16+ 7 1 0 52 52", station.JoinEvents, "the events of the join, as the watch's firmware sent them: what it asked with, authenticated, what it was answered with, the link up, associated, joining, the join over, two lines of its trace");
        Check.Equal(16u, station.LinkMilliseconds, "how long the link took");
        Check.That(station.JoinLayout == 1 && station.FirmwareOwnVersion == "16.2", "the layout of the order is the one the firmware's own version gives");

        WpaHandshake exchange = station.Handshake!;
        Check.That(exchange.Step == WpaStep.Done && exchange.Firsts == 1 && exchange.Thirds == 1 && exchange.PassedOver == 0 && !exchange.HasNewKeys, "the exchange of keys: one first message, one third, nothing passed over, the keys given");
        Check.That(station.KeyMessagesSent == 2 && firmware.PacketsTaken == 2 && firmware.AccessPoint.Taken == 2, "two messages went to the access point, and no other packet");
        Check.That(firmware.AccessPoint.FirstsSent == 1 && firmware.AccessPoint.ThirdsSent == 1 && firmware.AccessPoint.SecondsRefused == 0, "the access point sent each of its two once");
        Check.That(station.PortIsOpen && firmware.PortIsOpen, "the firmware was told to let the network's packets through");
        Check.That(station.PacketsAfterKeys == 6 && station.AddressQuestions == 2 && station.InternetPackets == 3 && station.NewerInternetPackets == 1, $"what the network broadcast then reached the host: {station.PacketsAfterKeys} packets");
        Check.Equal(-58, station.LinkSignal, "how strong the firmware hears the access point");
        Check.Equal(0, station.OtherPackets, "no packet of the network's came before the keys");
        Check.That(rig.Wifi.Frames!.PacketsGivenUp == 0 && rig.Wifi.Frames.Bad == 0 && station.BadEvents == 0, "nothing was given up and nothing failed to check");
        CheckStages(rig, s_stages);
        rig.CheckClean();

        Check.Case("The order as the firmware got it, byte by byte");
        byte[] order =
        [
            0, 0, 0, 0,
            10, 0, 0, 0, (byte)'B', (byte)'e', (byte)'n', (byte)'c', (byte)'h', (byte)'-', (byte)'H', (byte)'o', (byte)'m', (byte)'e',
            0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
            0xFF, 0, 0, 0, 16, 0, 0, 0, 0x40, 0x01, 0, 0, 0x90, 0x01, 0, 0, 0xFF, 0xFF, 0xFF, 0xFF,
            0, 0, 0, 0,
            0x02, 0x1A, 0x2B, 0x3C, 0x4D, 0x58, 0, 0, 1, 0, 0, 0, 0x0B, 0x10,
        ];
        Check.Equal(Hex(order), Hex(firmware.LastJoinOrder), "the newer layout: no version, the name, the look, the access point, one channel of twenty megahertz");

        Check.Case("The keys as the firmware got them, byte by byte");
        byte[] forOne = firmware.KeysGiven[0];
        byte[] forAll = firmware.KeysGiven[1];
        Check.That(forOne.Length == 164 && forAll.Length == 164, "164 bytes each");
        Check.Equal("0000000010000000", Hex(forOne.AsSpan(0, 8)), "the key of what is sent to the station: number 0, sixteen bytes");
        Check.Equal(Hex(firmware.AccessPoint.TemporalKey), Hex(forOne.AsSpan(8, 16)), "the key the access point worked out too");
        Check.Equal("0400000000000000", Hex(forOne.AsSpan(112, 8)), "AES, no flag");
        Check.Equal("01000000", Hex(forOne.AsSpan(132, 4)), "its count is said to be known");
        Check.Equal("00000000000000000000", Hex(forOne.AsSpan(136, 10)), "and starts at 0");
        Check.Equal("021A2B3C4D580000", Hex(forOne.AsSpan(156, 8)), "it is shared with the access point");
        Check.Equal("0100000010000000", Hex(forAll.AsSpan(0, 8)), "the key of what is broadcast: the access point's number for it, sixteen bytes");
        Check.Equal(Hex(firmware.AccessPoint.GroupKey), Hex(forAll.AsSpan(8, 16)), "the access point's key");
        Check.Equal("0400000000000000", Hex(forAll.AsSpan(112, 8)), "AES, no flag");
        Check.Equal("01000000000000006587A9CB2143", Hex(forAll.AsSpan(132, 14)), "where the access point is in its count: the four high bytes as a word, then the two low");
        Check.Equal("0000000000000000", Hex(forAll.AsSpan(156, 8)), "it is shared with no one station");
        bool restIsZero = true;
        for (int i = 24; i < 112; i++)
        {
            restIsZero &= forOne[i] == 0 && forAll[i] == 0;
        }

        Check.That(restIsZero, "nothing follows a key of sixteen bytes in the room for thirty-two");

        Check.Case("A second join, from the access point the first left the firmware on");
        byte[] firstNumber = firmware.AccessPoint.StationNonce;
        failure = rig.Wifi.Join(s_known);
        CheckOn(rig, failure, 0x58, "the watch is on the network again");
        Check.That(firmware.Leaves == 1 && firmware.JoinsAsked == 2, "the access point was left before the join was ordered again");
        Check.That(firstNumber.Length == 32 && Hex(firstNumber) != Hex(firmware.AccessPoint.StationNonce), "with another number of the station's than the first join's");
        Check.Equal("87 3 88 16+ 7 1 0 52 52", station.JoinEvents, "the link going down, which the firmware says of the access point left, is not taken for the new join's");
        rig.CheckClean();
    }

    private static void Layouts()
    {
        (int Major, int Minor, int Layout, int Length)[] versions =
        [
            (16, 0, 0, 70),
            (16, 1, 1, 78),
            (17, 0, 1, 78),
            (20, 27, 1, 78),
            (14, 2, 1, 78),
            (14, 3, 0, 70),
            (14, 4, 1, 78),
            (15, 9, 0, 70),
            (13, 2, 0, 70),
        ];
        foreach ((int major, int minor, int layout, int length) in versions)
        {
            Check.Case($"A firmware whose own version is {major}.{minor}");
            WifiRig rig = Joined(
                r =>
                {
                    r.Chip.Firmware.OwnMajor = major;
                    r.Chip.Firmware.OwnMinor = minor;
                },
                out string? failure);
            CheckOn(rig, failure, 0x58, "the watch is on the network");
            Check.That(rig.Wifi.Station!.JoinLayout == layout && rig.Chip.Firmware.LastJoinOrder.Length == length, $"the order is in layout {layout}, {length} bytes");
            Check.Equal(1, Program.Count(rig, $"wl: joins in layout {layout}, own version {major}.{minor}"), "which is said");
            rig.CheckClean();
        }

        Check.Case("A firmware that does not say its own version");
        WifiRig silent = Joined(r => r.Chip.Firmware.KnowsNoOwnVersion = true, out string? none);
        CheckOn(silent, none, 0x58, "the watch is on the network");
        Check.That(silent.Wifi.Station!.JoinLayout == 0 && silent.Chip.Firmware.LastJoinOrder.Length == 70, "the order is in the first layout, as the watch's own kernel goes on");
        Check.Equal(1, Program.Count(silent, "wl: wlc_ver: refused (-23)"), "the refusal is said");
        Check.Equal(1, Program.Count(silent, "wl: joins in layout 0, own version "), "and the layout, with no version");
        silent.CheckClean();

        Check.Case("The order in the first layout, byte by byte");
        byte[] order =
        [
            10, 0, 0, 0, (byte)'B', (byte)'e', (byte)'n', (byte)'c', (byte)'h', (byte)'-', (byte)'H', (byte)'o', (byte)'m', (byte)'e',
            0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
            0xFF, 0, 0, 0, 16, 0, 0, 0, 0x40, 0x01, 0, 0, 0x90, 0x01, 0, 0, 0xFF, 0xFF, 0xFF, 0xFF,
            0x02, 0x1A, 0x2B, 0x3C, 0x4D, 0x58, 0, 0, 1, 0, 0, 0, 0x0B, 0x10,
        ];
        Check.Equal(Hex(order), Hex(silent.Chip.Firmware.LastJoinOrder), "the name, the look, the access point, one channel");
    }

    private static void Orders()
    {
        Check.Case("What a join is made of, byte by byte");
        byte[] version = [1, 0, 16, 0, 20, 0, 27, 0, 0x45, 0x2F, 18, 0, 17, 0, 3, 0];
        Check.That(BcmJoin.LayoutFor(version) == 1 && BcmJoin.VersionText(version) == "17.3", "a firmware's own version is its seventh and eighth words");
        version[12] = 0x10;
        version[13] = 0x01;
        version[14] = 0;
        Check.That(BcmJoin.LayoutFor(version) == 1 && BcmJoin.VersionText(version) == "272.0", "each of two bytes, the low one first");
        Check.Equal("78563412", Hex(BcmJoin.Number(0x12345678)), "a number is four bytes, the low one first");
        Check.Equal(0x12345678u, BcmJoin.Load32([0, 0x78, 0x56, 0x34, 0x12], 1), "and is read back the same");
        Check.Equal("03000000A1A2A3A4A5A60000", Hex(BcmJoin.ValueWithAddress(3, [0xA1, 0xA2, 0xA3, 0xA4, 0xA5, 0xA6])), "a value with an address: the value, the address, two bytes");

        byte[] association = new byte[32];
        Check.Equal(0, BcmJoin.RequestElementsLength(association), "a firmware that kept nothing of what it asked with");
        association[0] = 104;
        Check.Equal(100, BcmJoin.RequestElementsLength(association), "the elements are what follows four bytes of the request");
        association[8] = 1;
        Check.Equal(94, BcmJoin.RequestElementsLength(association), "and an address more when the station asked to come back");
        association[0] = 9;
        Check.Equal(0, BcmJoin.RequestElementsLength(association), "a length shorter than what comes before the elements is none");
        association[8] = 0;
        association[0] = 5;
        association[1] = 4;
        Check.Equal(0, BcmJoin.RequestElementsLength(association), "nor is one longer than what is asked for");
        association[0] = 4;
        Check.Equal(1024, BcmJoin.RequestElementsLength(association), "the longest that is");

        byte[] key = BcmJoin.Key(2, [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16], [0xA1, 0xA2, 0xA3, 0xA4, 0xA5, 0xA6], [0x11, 0x22, 0x33, 0x44, 0x55, 0x66]);
        Check.Equal(164, key.Length, "a key is 164 bytes");
        Check.Equal("02000000100000000102030405060708090A0B0C0D0E0F10", Hex(key.AsSpan(0, 24)), "which key, its length, the key");
        Check.Equal("0400000000000000" + "000000000000000000000000" + "0100000000000000" + "334455661122", Hex(key.AsSpan(112, 34)), "AES, no flag, a count that is known, its high word then its low");
        Check.Equal("A1A2A3A4A5A60000", Hex(key.AsSpan(156, 8)), "the station it is shared with");
        bool threw = false;
        try
        {
            BcmJoin.Key(0, new byte[33], default, new byte[6]);
        }
        catch (ArgumentException)
        {
            threw = true;
        }

        Check.That(threw, "a key longer than thirty-two bytes is refused");

        Check.Case("A packet for the firmware to send, and one it gives");
        byte[] sent = BcmPacket.ToSend([1, 2, 3, 4, 5, 6], [7, 8, 9, 10, 11, 12], 0x888E, 7, [0xAA, 0xBB, 0xCC]);
        Check.Equal("200700000102030405060708090A0B0C888EAABBCC", Hex(sent), "four bytes with the version and the priority, where it goes, where it comes from, its type, what it carries");
        Check.Equal(4, BcmPacket.Start(sent, out string why), "read back, the packet starts after the four bytes");
        Check.Equal(0x888E, (int)BcmPacket.TypeOf(sent.AsSpan(4)), "and its type is read the high byte first");
        byte[] further = [0x20, 0, 0, 2, 0xDD, 0xDD, 0xDD, 0xDD, 0xDD, 0xDD, 0xDD, 0xDD, .. sent.AsSpan(4)];
        Check.Equal(12, BcmPacket.Start(further, out why), "it starts further in when the four bytes say words come before it");
        byte[] older = [0x10, 0, 0, 9, .. sent.AsSpan(4)];
        Check.Equal(4, BcmPacket.Start(older, out why), "the older version of the four bytes has no such words");
        Check.That(BcmPacket.Start([0x20, 0, 0], out why) < 0 && why == "3 bytes", "three bytes hold no packet");
        byte[] newer = [0x30, 0, 0, 0, .. sent.AsSpan(4)];
        Check.That(BcmPacket.Start(newer, out why) < 0 && why == "link version 3", "nor does another version of the four bytes");
        Check.That(BcmPacket.Start(sent.AsSpan(0, 17), out why) < 0 && why == "17 bytes, packet at 4", "nor what stops before a packet's type");
        byte[] past = [0x20, 0, 0, 3, .. sent.AsSpan(4)];
        Check.That(BcmPacket.Start(past, out why) < 0 && why == "21 bytes, packet at 16", "nor words that go past the end");

        Check.Case("The word for a channel in a join");
        WifiRig rig = Joined(null, out _);
        List<WifiNetwork> networks = rig.Wifi.Station!.Networks;
        Check.Equal(0x100B, (int)BcmJoin.ChannelWordOf(networks[0]), "channel 11 on 2.4 GHz");
        Check.That(networks[2].ChannelWord == 0xE06A && BcmJoin.ChannelWordOf(networks[2]) == 0xD064, "a wide channel on 5 GHz is named by the channel its beacon is on, twenty megahertz wide");
        WifiNetwork? six = networks.Find(n => n.Name == "Six");
        Check.That(six is not null && BcmJoin.ChannelWordOf(six) == 0x5005, "channel 5 on 6 GHz");
    }

    private static void NetworksNotJoined()
    {
        Check.Case("A network that is not around");
        WifiRig rig = Joined(null, out string? failure, Named("Bench-Homf"));
        Check.Fails(failure, "the network to join was not heard", "a name one letter away is another network");
        Check.That(rig.Wifi.Station!.JoinStep == WifiJoinStep.NotHeard && rig.Wifi.JoinFailure == failure && rig.Wifi.Station.JoinTarget is null, "the join stopped before anything was asked");
        Check.That(rig.Chip.Firmware.JoinsAsked == 0 && rig.Chip.Firmware.Infrastructure == 0xFF && rig.Chip.Firmware.PowerSave == 2, "and the firmware was told nothing");
        Check.Equal(0, Since(rig).Count, "no stage is named by the join itself, and nothing is read of the firmware's memory");
        rig.CheckClean();

        (string Name, string Kind)[] others = [("Open Cafe", "open"), ("New-WPA3", "wpa3"), ("Old-WPA", "wpa"), ("Office", "eap"), ("Hotel", "owe")];
        foreach ((string name, string kind) in others)
        {
            Check.Case($"A network that is {kind}");
            rig = Joined(null, out failure, Named(name));
            Check.Fails(failure, $"the network to join is {kind}, which is not joined yet", "it is heard and not joined");
            Check.That(rig.Wifi.Station!.JoinStep == WifiJoinStep.NotHeard && rig.Chip.Firmware.JoinsAsked == 0, "nothing was asked of the firmware");
            rig.CheckClean();
        }

        Check.Case("A network that takes a passphrase or WPA3");
        rig = Joined(null, out failure, Named("Both"));
        CheckOn(rig, failure, 0x05, "it is joined with the passphrase");
        Check.Equal(6, rig.Wifi.Station!.JoinTarget!.Channel, "on the band it is heard best on");
        rig.CheckClean();

        Check.Case("A network whose access point wants frames of management protected");
        rig = Joined(
            r =>
            {
                byte[] element = ModelNetwork.Newer(ModelNetwork.Passphrase);
                element[^2] = 0xC0;
                r.Chip.Firmware.Air.Clear();
                r.Chip.Firmware.Air.Add(new ModelNetwork(ModelNetwork.Ascii("Bench-Home"), 0x58, ModelNetwork.On2 | 11, -48, ModelNetwork.AccessPoint | ModelNetwork.Private, element));
            },
            out failure);
        Check.Fails(failure, "not joined: frames of management must be protected", "it is not joined: this station does not protect them");
        Check.That(rig.Wifi.Station!.JoinStep == WifiJoinStep.Refused && rig.Chip.Firmware.JoinsAsked == 0 && rig.Chip.Firmware.Leaves == 0, "no join was ordered, and none left");
        rig.CheckClean();
    }

    private static void FirmwaresThatRefuse()
    {
        foreach (string setting in new[] { "wpa_auth", "auth", "wsec", "wpaie" })
        {
            Check.Case($"A firmware that refuses {setting}");
            WifiRig rig = Joined(r => r.Chip.Firmware.RefusesSetting = setting, out string? failure);
            Check.Fails(failure, $"{setting}: refused (-2)", "the join stops on it");
            Check.That(rig.Wifi.Station!.JoinStep == WifiJoinStep.Refused && rig.Chip.Firmware.JoinsAsked == 0, "no join is ordered");
            Check.That(rig.Wifi.Station.JoinTries == 2 && rig.Chip.Firmware.Leaves == 0, "the other access point is tried the same, and none is left that was not asked for");
            rig.CheckClean();
        }

        Check.Case("A firmware that refuses to be told the kind of network");
        WifiRig refused = Joined(r => r.Chip.Firmware.RefusesSetting = "infra", out string? why);
        Check.Fails(why, "infra: refused (-2)", "the join stops on it");
        Check.That(refused.Wifi.Station!.JoinStep == WifiJoinStep.Refused && refused.Wifi.Station.JoinTries == 0 && refused.Chip.Firmware.JoinsAsked == 0, "before any access point is asked for");
        refused.CheckClean();

        Check.Case("A firmware that refuses the order");
        refused = Joined(r => r.Chip.Firmware.RefusesJoin = true, out why);
        Check.Fails(why, "join: refused (-2)", "the join stops on it");
        Check.That(refused.Wifi.Station!.JoinStep == WifiJoinStep.Refused && refused.Chip.Firmware.JoinsAsked == 2 && refused.Chip.Firmware.JoinedTo is null, "each of the two access points was asked for, and the firmware is on none");
        refused.CheckClean();

        Check.Case("A firmware that refuses this driver's own choices");
        WifiRig choosy = Joined(r => r.Chip.Firmware.RefusesChoices = true, out why);
        CheckOn(choosy, why, 0x58, "the watch is on the network all the same");
        Check.That(choosy.Chip.Firmware.PowerSave == 2 && choosy.Chip.Firmware.RoamingOff == 0 && choosy.Chip.Firmware.HoldsKeys == 0, "the firmware kept its own");
        Check.That(Program.Count(choosy, "wl: pm: refused (-23)") == 1 && Program.Count(choosy, "wl: roam_off: refused (-23)") == 1 && Program.Count(choosy, "wl: buf_key_b4_m4: refused (-23)") == 1, "each refusal is said");
        choosy.CheckClean();

        Check.Case("A firmware that does not hold keys back");
        WifiRig plain = Joined(null, out _);
        WifiRig hasty = Joined(r => r.Chip.Firmware.KnowsNoKeyHolding = true, out why);
        CheckOn(hasty, why, 0x58, "the watch is on the network");
        Check.Equal(plain.Delay.Total + 50000, hasty.Delay.Total, "the last message is given fifty milliseconds to leave before the keys go in");
        hasty.CheckClean();

        Check.Case("A firmware that protects frames of management unless told not to");
        WifiRig careful = Joined(r => r.Chip.Firmware.Protection = 1, out why);
        CheckOn(careful, why, 0x58, "the watch is on the network");
        Check.Equal(0u, careful.Chip.Firmware.Protection, "it was told not to: this station's element says it does not");
        careful.CheckClean();

        Check.Case("A firmware that does not know that question");
        careful = Joined(r => r.Chip.Firmware.KnowsNoProtection = true, out why);
        CheckOn(careful, why, 0x58, "the watch is on the network");
        Check.Equal(1, Program.Count(careful, "wl: mfp: refused (-23)"), "the refusal is said, once: for the one access point asked for");
        careful.CheckClean();

        Check.Case("A firmware that refuses a key");
        WifiRig keyless = Joined(r => r.Chip.Firmware.RefusesKeys = true, out why);
        Check.Equal("the station's key, wsec_key: refused (-2)", why, "the join stops on it, and says which key");
        Check.That(keyless.Wifi.Station!.JoinStep == WifiJoinStep.Linked && !keyless.Wifi.Station.PortIsOpen && !keyless.Chip.Firmware.PortIsOpen, "linked and no further: the port stays shut");
        Check.That(keyless.Chip.Firmware.Leaves == 2 && keyless.Chip.Firmware.JoinedTo is null, "each access point was left");
        keyless.CheckClean();

        Check.Case("A firmware that refuses the key of what is broadcast");
        keyless = Joined(r => r.Chip.Firmware.RefusesBroadcastKey = true, out why);
        Check.Equal("the broadcast key, wsec_key: refused (-2)", why, "the join stops on it, and says which key");
        Check.That(keyless.Wifi.Station!.JoinStep == WifiJoinStep.Linked && keyless.Chip.Firmware.KeysGiven.Count == 1 && !keyless.Chip.Firmware.PortIsOpen, "the station's own key went in, and the port stays shut");
        keyless.CheckClean();

        Check.Case("A firmware that refuses to be told the ciphers once the keys are in");
        keyless = Joined(r => r.Chip.Firmware.RefusesCiphersAfterKeys = true, out why);
        Check.Fails(why, "wsec: refused (-2)", "the join stops on it, as the watch's own kernel stops");
        Check.That(keyless.Wifi.Station!.JoinStep == WifiJoinStep.Linked && keyless.Wifi.Station.Handshake!.HasNewKeys && !keyless.Wifi.Station.PortIsOpen && !keyless.Chip.Firmware.PortIsOpen, "the keys are not said to be in, and the port stays shut");
        keyless.CheckClean();

        Check.Case("A join with no firmware running");
        WifiRig idle = WifiRig.Found();
        Check.Equal("no firmware running", idle.Wifi.Join(s_known), "it is refused");
        idle.CheckClean();

        Check.Case("A firmware that refuses to open the port");
        WifiRig shut = Joined(r => r.Chip.Firmware.RefusesPort = true, out why);
        CheckOn(shut, why, 0x58, "the watch is on the network: the keys are in");
        Check.That(!shut.Wifi.Station!.PortIsOpen && Program.Count(shut, "wl: port: refused (-23)") == 1, "and the refusal is said");
        Check.Equal(1, Program.Count(shut, "key: in, broadcast key 1, port not opened"), "with the keys");
        shut.CheckClean();

        Check.Case("A firmware that takes one frame at a time");
        WifiRig narrow = Joined(r => r.Chip.Firmware.Window = 1, out why);
        Check.Fails(why, "the firmware takes no packet", "no message of the exchange of keys can go: the one frame it takes is kept for what it is asked");
        Check.That(narrow.Chip.Firmware.PacketsTaken == 0 && narrow.Wifi.Station!.KeyMessagesSent == 0, "none was sent");
        narrow.CheckClean();

        Check.Case("A firmware that takes two");
        narrow = Joined(r => r.Chip.Firmware.Window = 2, out why);
        CheckOn(narrow, why, 0x58, "the watch is on the network");
        narrow.CheckClean();
    }

    private static void JoinsThatGetNoLink()
    {
        Check.Case("A firmware that says nothing of a join");
        WifiRig rig = Joined(r => r.Chip.Firmware.SaysNothingOfJoin = true, out string? failure);
        BcmStation station = rig.Wifi.Station!;
        Check.Fails(failure, "no link after 10000 ms", "the join is given ten seconds");
        Check.That(station.JoinStep == WifiJoinStep.Asked && station.JoinTries == 2 && station.JoinTarget!.Channel == 100, "then the other access point is asked for, and no third");
        Check.That(rig.Chip.Firmware.JoinsAsked == 2 && rig.Chip.Firmware.Leaves == 2, "each was asked for and left");
        Check.Equal(string.Empty, station.JoinEvents, "no event came");
        Check.Equal(2, Program.Count(rig, "join: no event, 10000 ms"), "which is said for each");
        Check.Equal(1, Program.Count(rig, "join: no link after 10000 ms"), "the first try's failure is said before the second");
        Check.That(station.Handshake is null && station.KeyMessagesSent == 0, "no exchange of keys was started");
        rig.CheckClean();

        Check.Case("An access point that does not answer");
        rig = Joined(r => r.Chip.Firmware.AccessPointIsSilent = true, out failure);
        station = rig.Wifi.Station!;
        Check.Fails(failure, "the access point did not answer", "the firmware says the join ran out of time");
        Check.That(station.JoinStep == WifiJoinStep.Asked && station.JoinTries == 2, "both access points were asked for");
        Check.Equal("0/2/0", station.JoinEvents, "the event is kept with how it went");
        List<string> after = Since(rig);
        Check.That(after.Exists(l => l.StartsWith("fw: ran, flags ", StringComparison.Ordinal)) && after.Exists(l => l.StartsWith("bcm: signals ", StringComparison.Ordinal)), "what the firmware left in its memory and what the frames counted are said after a join that did not go through");
        rig.CheckClean();

        Check.Case("An access point that refuses the station");
        rig = Joined(r => r.Chip.Firmware.AccessPointRefuses = true, out failure);
        station = rig.Wifi.Station!;
        Check.Fails(failure, "the join ended with 1", "the firmware says the join failed");
        Check.Equal("87 3 7/1/17 0/1/0", station.JoinEvents, "the events say where: authenticated, then refused with the access point's reason");
        Check.That(station.JoinStep == WifiJoinStep.Asked && rig.Chip.Firmware.JoinedTo is null, "no link came");
        rig.CheckClean();

        Check.Case("An access point that lets the station go right after the link");
        rig = Joined(r => r.Chip.Firmware.DropsAfterLink = true, out failure);
        station = rig.Wifi.Station!;
        Check.Fails(failure, "the access point let the station go (reason 2)", "the join ends on it");
        Check.That(station.JoinStep == WifiJoinStep.Linked && rig.Chip.Firmware.KeysGiven.Count == 0, "linked, and no keys");
        rig.CheckClean();

        Check.Case("A firmware that stops hearing the access point right after the link");
        rig = Joined(r => r.Chip.Firmware.LosesAccessPoint = true, out failure);
        station = rig.Wifi.Station!;
        Check.Fails(failure, "the link went down (reason 1)", "the join ends on the link going down, with no goodbye from the access point");
        Check.Equal("87 3 88 16+ 16-", station.JoinEvents, "the events tell the link that came up from the one that went down");
        Check.That(station.JoinStep == WifiJoinStep.Linked && rig.Chip.Firmware.KeysGiven.Count == 0, "linked, and no keys given");
        rig.CheckClean();

        Check.Case("An access point that is not there any more");
        WifiRig gone = WifiRig.Found();
        Check.Null(gone.Wifi.StartFirmware(WifiRig.Firmware()), "the firmware runs");
        Check.Null(gone.Wifi.LookForNetworks(), "the scan ends");
        gone.Chip.Firmware.Air.Clear();
        failure = gone.Wifi.Join(s_known);
        Check.Fails(failure, "the firmware did not find the access point", "the firmware says it found none");
        Check.Equal("0/3/0", gone.Wifi.Station!.JoinEvents, "the event is kept with how it went");
        gone.CheckClean();
    }

    private static void OtherAccessPoint()
    {
        Check.Case("The nearest access point does not answer, the other does");
        WifiRig rig = Joined(
            r =>
            {
                r.Chip.Firmware.AccessPointIsSilent = true;
                r.Chip.Firmware.OnlyWrongWith = 0x58;
            },
            out string? failure);
        BcmStation station = rig.Wifi.Station!;
        CheckOn(rig, failure, 0x50, "the watch is on the network");
        Check.That(station.JoinTries == 2 && station.JoinTarget!.Channel == 100 && station.JoinTarget.Band == 5, "at the second try, on the other band");
        Check.Equal("021A2B3C4D5000000100000064D0", Hex(rig.Chip.Firmware.LastJoinOrder.AsSpan(64, 14)), "the order names that access point and the channel its beacon is on");
        Check.Equal(1, Program.Count(rig, "join: the access point did not answer"), "the first try's failure is said");
        Check.That(rig.Chip.Firmware.JoinsAsked == 2 && rig.Chip.Firmware.Leaves == 1, "the first was left before the second was asked for");
        Check.Equal("87 3 88 16+ 7 1 0 52 52", station.JoinEvents, "the events kept are the second try's");
        rig.CheckClean();

        Check.Case("The nearest access point sends no keys, the other does");
        rig = Joined(
            r =>
            {
                r.Chip.Firmware.AccessPointSendsNoKeys = true;
                r.Chip.Firmware.OnlyWrongWith = 0x58;
            },
            out failure);
        CheckOn(rig, failure, 0x50, "the watch is on the network");
        Check.Equal(1, Program.Count(rig, "join: no keys after 8000 ms"), "the first try waited eight seconds for keys, which is said");
        Check.Equal(1, Program.Count(rig, "key: 0 first, 0 third, 0 sent"), "with what came: nothing");
        Check.Equal(1, rig.Chip.Firmware.Leaves, "the first was left");
        rig.CheckClean();

        Check.Case("What the firmware says late of an access point that was left");
        rig = Joined(
            r =>
            {
                r.Chip.Firmware.AccessPointSendsNoKeys = true;
                r.Chip.Firmware.OnlyWrongWith = 0x58;
                r.Chip.Firmware.ReadsBeforeLeaveIsSaid = 100;
            },
            out failure);
        CheckOn(rig, failure, 0x50, "the watch is on the other access point: the first one's link going down, said during the second try, did not end it");
        Check.Equal("87 3 88 16+ 7 1 0 52 52", rig.Wifi.Station!.JoinEvents, "and is not among the second try's events");
        rig.CheckClean();

        Check.Case("Four access points of one name");
        rig = Joined(
            r =>
            {
                r.Chip.Firmware.Air.Add(new ModelNetwork(ModelNetwork.Ascii("Bench-Home"), 0x51, ModelNetwork.On5 | 36, -65, ModelNetwork.AccessPoint | ModelNetwork.Private, ModelNetwork.Newer(ModelNetwork.Passphrase)));
                r.Chip.Firmware.Air.Add(new ModelNetwork(ModelNetwork.Ascii("Bench-Home"), 0x52, ModelNetwork.On5 | 40, -66, ModelNetwork.AccessPoint | ModelNetwork.Private, ModelNetwork.Newer(ModelNetwork.Passphrase)));
                r.Chip.Firmware.AccessPointIsSilent = true;
            },
            out failure);
        Check.Fails(failure, "the access point did not answer", "none answers");
        Check.That(rig.Wifi.Station!.JoinTries == 3 && rig.Chip.Firmware.JoinsAsked == 3, "three are asked for, the strongest first, and not the fourth");
        Check.Equal(36, rig.Wifi.Station.JoinTarget!.Channel, "the last asked for is the third strongest");
        rig.CheckClean();
    }

    private static void HowThingsCome()
    {
        Check.Case("The access point's first message before the link is said");
        WifiRig rig = Joined(r => r.Chip.Firmware.KeysBeforeLink = true, out string? failure);
        CheckOn(rig, failure, 0x58, "the watch is on the network: the message was kept for the exchange");
        Check.Equal(1, rig.Wifi.Station!.Handshake!.Firsts, "and answered once");
        rig.CheckClean();

        Check.Case("The end of the join said before the link");
        rig = Joined(r => r.Chip.Firmware.EndsJoinBeforeLink = true, out failure);
        CheckOn(rig, failure, 0x58, "the watch is on the network");
        Check.Equal("87 3 88 0 16+ 7 1 52 52", rig.Wifi.Station!.JoinEvents, "the events in the order they came");
        rig.CheckClean();

        Check.Case("Packets of the network's before the keys");
        rig = Joined(r => r.Chip.Firmware.PacketsBeforeKeys = 3, out failure);
        CheckOn(rig, failure, 0x58, "the watch is on the network");
        Check.That(rig.Wifi.Station!.OtherPackets == 3 && rig.Wifi.Station.PacketsAfterKeys == 6, "they are counted apart from what comes after the keys");
        Check.Equal(1, Program.Count(rig, "net: 0800 from ..3C:4D:99 before the keys"), "the first is said, once");
        rig.CheckClean();

        Check.Case("A message of an exchange of keys from another address than the access point's");
        rig = Joined(r => r.Chip.Firmware.StrangerSendsKeyMessage = true, out failure);
        CheckOn(rig, failure, 0x58, "the watch is on the network");
        Check.That(rig.Wifi.Station!.Handshake!.Firsts == 1 && rig.Wifi.Station.KeyMessagesSent == 2 && rig.Wifi.Station.OtherPackets == 1, "it is not answered");
        Check.Equal(1, Program.Count(rig, "net: 888E from ..3C:4D:99 before the keys"), "and is said");
        rig.CheckClean();

        Check.Case("Packets with words before them");
        rig = Joined(r => r.Chip.Firmware.WordsBeforePacket = 3, out failure);
        CheckOn(rig, failure, 0x58, "the watch is on the network: a message of the exchange is read where its packet starts");
        rig.CheckClean();

        Check.Case("Events in frames of the data kind");
        rig = Joined(r => r.Chip.Firmware.EventsAsData = true, out failure);
        CheckOn(rig, failure, 0x58, "the watch is on the network");
        rig.CheckClean();

        Check.Case("Things that come slowly");
        rig = Joined(r => r.Chip.Firmware.ReadsBetweenResults = 40, out failure);
        CheckOn(rig, failure, 0x58, "the watch is on the network");
        Check.That(rig.Wifi.Station!.LinkMilliseconds > 200, $"after as long as the link took: {rig.Wifi.Station.LinkMilliseconds} ms");
        rig.CheckClean();

        Check.Case("A firmware that asks the access point with an element of its own making");
        rig = Joined(r => r.Chip.Firmware.AsksWithOwnElement = true, out failure);
        CheckOn(rig, failure, 0x58, "the watch is on the network: the exchange carried the element the firmware asked with");
        Check.Equal(1, Program.Count(rig, "join: asked with its own element, 22 bytes"), "which is said");
        rig.CheckClean();

        Check.Case("A firmware that keeps nothing of what it asked with");
        rig = Joined(r => r.Chip.Firmware.KeepsNoRequest = true, out failure);
        CheckOn(rig, failure, 0x58, "the watch is on the network: the exchange carried the element the firmware was given");
        rig.CheckClean();

        Check.Case("An access point that names the key in its first message");
        rig = Joined(r => r.Chip.Firmware.AccessPoint.NamesKey = true, out failure);
        CheckOn(rig, failure, 0x58, "the watch is on the network");
        rig.CheckClean();

        Check.Case("An access point whose key for what it broadcasts is its second, further in its count");
        rig = Joined(
            r =>
            {
                r.Chip.Firmware.AccessPoint.GroupIndex = 2;
                r.Chip.Firmware.AccessPoint.GroupSequence = [0xF1, 0xE2, 0xD3, 0xC4, 0xB5, 0xA6, 0, 0];
            },
            out failure);
        CheckOn(rig, failure, 0x58, "the watch is on the network: the firmware has that key with its number and its count");
        Check.Equal("02000000", Hex(rig.Chip.Firmware.KeysGiven[1].AsSpan(0, 4)), "its number");
        Check.Equal("D3C4B5A6F1E2", Hex(rig.Chip.Firmware.KeysGiven[1].AsSpan(140, 6)), "its count, the high word then the low");
        Check.Equal(1, Program.Count(rig, "key: in, broadcast key 2, port open"), "which is said");
        rig.CheckClean();

        Check.Case("What is signalled not read once during a join");
        rig = WifiRig.Found();
        Check.Null(rig.Wifi.StartFirmware(WifiRig.Firmware()), "the firmware runs");
        Check.Null(rig.Wifi.LookForNetworks(), "the scan ends");
        rig.Controller.FailArgument = FirmwareChecks.SignalsRead;
        rig.Controller.FailArgumentSkips = 20;
        failure = rig.Wifi.Join(s_known);
        CheckOn(rig, failure, 0x58, "the watch is on the network all the same");
        Check.That(rig.Wifi.Frames!.RegisterFailures == 1 && rig.Bus.Host.Failures == 1, "the one command lost is counted");
        rig.CheckClean();
    }

    private static void ExchangesThatFail()
    {
        Check.Case("A passphrase that is not the network's");
        WifiRig rig = Joined(null, out string? failure, new WifiKnownNetwork(s_known.Name, Encoding.ASCII.GetBytes("a bench passphrasE")));
        BcmStation station = rig.Wifi.Station!;
        WifiFirmwareModel firmware = rig.Chip.Firmware;
        Check.Fails(failure, "the access point let the station go (reason 2): is the passphrase the network's?", "the access point never sends its keys and lets the station go, and the question is asked");
        Check.That(station.JoinStep == WifiJoinStep.Linked && station.JoinTries == 2, "linked and no further, on both access points");
        Check.That(firmware.KeysGiven.Count == 0 && !firmware.PortIsOpen && !station.PortIsOpen, "no key was given and the port stays shut");
        Check.That(station.Handshake!.Firsts == 3 && station.Handshake.Thirds == 0 && station.KeyMessagesSent == 3, "each of the access point's three first messages was answered");
        Check.Equal(3, firmware.AccessPoint.SecondsRefused, "and each answer failed the access point's check");
        Check.Equal(2, Program.Count(rig, "key: 3 first, 0 third, 3 sent"), "which is said for each access point");
        CheckStages(rig, s_wrongPassphraseStages);
        string all = string.Join("\n", rig.Log.Lines);
        Check.That(!all.Contains("passphrasE", StringComparison.Ordinal) && !all.Contains(ModelAccessPoint.BenchPassphrase, StringComparison.Ordinal), "no stage holds a passphrase");
        rig.CheckClean();

        Check.Case("An access point that never starts the exchange");
        rig = Joined(r => r.Chip.Firmware.AccessPointSendsNoKeys = true, out failure);
        station = rig.Wifi.Station!;
        Check.Fails(failure, "no keys after 8000 ms", "the keys are waited for eight seconds");
        Check.That(!failure!.Contains("passphrase", StringComparison.Ordinal), "and nothing is asked of the passphrase: no message came to answer");
        Check.That(station.JoinStep == WifiJoinStep.Linked && rig.Chip.Firmware.Leaves == 2, "linked and no further; each access point was left");
        rig.CheckClean();

        Check.Case("An access point whose keys fail their check");
        rig = Joined(r => r.Chip.Firmware.AccessPoint.SpoilsCheck = true, out failure);
        station = rig.Wifi.Station!;
        Check.Fails(failure, "the access point let the station go (reason 2)", "they are passed over until the access point gives up");
        Check.That(!failure!.Contains("passphrase", StringComparison.Ordinal), "nothing is asked of the passphrase: the access point took the station's check");
        Check.That(station.Handshake!.Thirds == 0 && station.Handshake.PassedOver == 3 && station.Handshake.LastPassedOver == "a check that fails", $"each of the three is counted: {station.Handshake.PassedOver} passed over");
        Check.Equal(0, rig.Chip.Firmware.KeysGiven.Count, "no key is given to the chip");
        Check.Equal(2, Program.Count(rig, "key: 1 first, 0 third, 1 sent, 3 passed over (a check that fails)"), "which is said");
        rig.CheckClean();

        Check.Case("An access point that says other security in its keys than in its beacon");
        rig = Joined(r => r.Chip.Firmware.AccessPoint.ChangesSecurity = true, out failure);
        Check.Fails(failure, "the access point's security is not its beacon's", "the join ends on it");
        Check.That(rig.Wifi.Station!.JoinStep == WifiJoinStep.Linked && rig.Chip.Firmware.KeysGiven.Count == 0 && rig.Wifi.Station.KeyMessagesSent == 1, "no key is given and the last message is not sent");
        rig.CheckClean();

        Check.Case("An access point that sends no key for what it broadcasts");
        rig = Joined(r => r.Chip.Firmware.AccessPoint.SendsNoGroupKey = true, out failure);
        Check.Fails(failure, "the access point sent no key for what it broadcasts", "the join ends on it");
        Check.Equal(0, rig.Chip.Firmware.KeysGiven.Count, "no key is given: not the station's own either");
        rig.CheckClean();
    }

    private static void AfterTheKeys()
    {
        Check.Case("The station's last message is lost on the way");
        WifiRig rig = Joined(r => r.Chip.Firmware.LastMessagesLost = 1, out string? failure);
        BcmStation station = rig.Wifi.Station!;
        CheckOn(rig, failure, 0x58, "the watch is on the network");
        Check.That(rig.Chip.Firmware.AccessPoint.ThirdsSent == 2 && station.Handshake!.Thirds == 2 && station.KeyMessagesSent == 3, "the access point sent its keys again, and the last message went again");
        Check.Equal(2, rig.Chip.Firmware.KeysGiven.Count, "the chip was not given the keys a second time");
        rig.CheckClean();

        Check.Case("An access point that lets the station go once the keys are in");
        rig = Joined(r => r.Chip.Firmware.DropsAfterKeys = true, out failure);
        station = rig.Wifi.Station!;
        Check.Fails(failure, "the access point let the station go (reason 2), after the keys", "the join is not kept");
        Check.That(station.JoinStep == WifiJoinStep.Left && station.JoinTries == 2, "which is told from a join that got no keys, and the other access point is tried");
        rig.CheckClean();

        Check.Case("A network that broadcasts nothing");
        rig = Joined(r => r.Chip.Firmware.Traffic = 0, out failure);
        CheckOn(rig, failure, 0x58, "the watch is on the network: nothing has to come");
        Check.Equal(1, Program.Count(rig, "net: 0 packets in 3000 ms, 0 arp 0 ip 0 ip6"), "and that nothing came is said");
        rig.CheckClean();

        Check.Case("A network that broadcasts more than is kept at once");
        rig = Joined(r => r.Chip.Firmware.Traffic = 200, out failure);
        CheckOn(rig, failure, 0x58, "the watch is on the network");
        Check.That(rig.Wifi.Station!.PacketsAfterKeys == 200 && rig.Wifi.Frames!.PacketsGivenUp == 0, $"each packet is counted, as they are taken as they come: {rig.Wifi.Station.PacketsAfterKeys}");
        rig.CheckClean();
    }

    private static void Numbers()
    {
        Check.Case("The number a station draws for a join");
        WifiRig one = Joined(null, out _);
        WifiRig same = Joined(null, out _);
        byte[] first = one.Chip.Firmware.AccessPoint.StationNonce;
        Check.That(first.Length == 32 && Hex(first) != new string('0', 64), "thirty-two bytes that are not zeros");
        Check.Equal(Hex(first), Hex(same.Chip.Firmware.AccessPoint.StationNonce), "with no clock, the bench draws the same for the same start: a run can be told from a change");

        long tick = 1000;
        WifiRig clocked = Joined(null, out string? failure, clock: () => tick += 7919);
        Check.Null(failure, "with a clock, the watch is on the network");
        byte[] withClock = clocked.Chip.Firmware.AccessPoint.StationNonce;
        Check.That(Hex(withClock) != Hex(first), "and the number is another");

        tick = 5000;
        WifiRig later = Joined(null, out failure, clock: () => tick += 7919);
        Check.Null(failure, "at another time, the watch is on the network");
        Check.That(Hex(later.Chip.Firmware.AccessPoint.StationNonce) != Hex(withClock), "and the number is another again");

        // The second access point of a join that tries two: another number for each.
        WifiRig two = Joined(
            r =>
            {
                r.Chip.Firmware.DropsAfterKeys = true;
                r.Chip.Firmware.OnlyWrongWith = 0x58;
            },
            out failure);
        Check.Null(failure, "a join that tries two access points ends on the second");
        Check.That(Hex(two.Chip.Firmware.AccessPoint.StationNonce) != Hex(first), "with another number than the first try's");
    }

    private static void NetworkFiles()
    {
        Check.Case("The file a build is told its network in");
        WifiKnownNetwork? network = WifiNetworkFile.Read(Encoding.ASCII.GetBytes("ssid=Bench-Home\npassphrase=a bench passphrase\n"), out string why);
        Check.That(network is not null && why.Length == 0, "two lines name a network");
        Check.Equal("Bench-Home|a bench passphrase", network is null ? why : $"{Encoding.ASCII.GetString(network.Name)}|{Encoding.ASCII.GetString(network.Passphrase)}", "its name and its passphrase, each up to its line's end");
        network = WifiNetworkFile.Read(Encoding.ASCII.GetBytes("# mine\r\npassphrase=with = and spaces  \r\n\r\nssid= My Network \r\nother=1"), out why);
        Check.Equal(" My Network |with = and spaces  ", network is null ? why : $"{Encoding.ASCII.GetString(network.Name)}|{Encoding.ASCII.GetString(network.Passphrase)}", "in either order, among other lines, with Windows' line ends; spaces and signs are part of each");
        network = WifiNetworkFile.Read(Encoding.ASCII.GetBytes("ssid=N\npassphrase=12345678"), out why);
        Check.That(network is not null && network.Passphrase.Length == 8, "a last line with no end, and the shortest passphrase");
        network = WifiNetworkFile.Read(Encoding.UTF8.GetBytes("ssid=Caf\u00e9\npassphrase=" + new string('x', 63) + "\n"), out why);
        Check.That(network is not null && network.Name.Length == 5 && network.Passphrase.Length == 63, "a name is bytes, and the longest passphrase is sixty-three");

        (string Text, string Why)[] wrong =
        [
            (string.Empty, "the network file names no network"),
            ("passphrase=12345678\n", "the network file names no network"),
            ("ssid=\npassphrase=12345678\n", "the network file has a name of 0 bytes"),
            ("ssid=" + new string('n', 33) + "\npassphrase=12345678\n", "the network file has a name of 33 bytes"),
            ("ssid=N\n", "the network file has no passphrase"),
            ("ssid=N\npassphrase=1234567\n", "the network file has a passphrase of 7 bytes"),
            ("ssid=N\npassphrase=" + new string('s', 64) + "\n", "the network file has a passphrase of 64 bytes"),
            ("SSID=N\npassphrase=12345678\n", "the network file names no network"),
            (" ssid=N\npassphrase=12345678\n", "the network file names no network"),
        ];
        foreach ((string text, string expected) in wrong)
        {
            network = WifiNetworkFile.Read(Encoding.ASCII.GetBytes(text), out why);
            Check.That(network is null && why == expected, network is null && why == expected ? $"no network: \"{why}\"" : $"expected \"{expected}\", got \"{why}\"");
        }

        network = WifiNetworkFile.Read(Encoding.ASCII.GetBytes("ssid=N\npassphrase=secret7\n"), out why);
        Check.That(network is null && !why.Contains("secret", StringComparison.Ordinal), "what a file lacks is said without any of its passphrase");

        Check.Case("The bench's network file with a passphrase that is not the network's");
        string wrongPath = System.IO.Path.Combine(AppContext.BaseDirectory, "bench-network-wrong.txt");
        network = System.IO.File.Exists(wrongPath) ? WifiNetworkFile.Read(System.IO.File.ReadAllBytes(wrongPath), out why) : null;
        Check.That(network is not null && Encoding.ASCII.GetString(network.Name) == "Bench-Home" && Encoding.ASCII.GetString(network.Passphrase) != ModelAccessPoint.BenchPassphrase, "it names the model's network with another passphrase");

        Check.Case("The bench's own network file, in the repository");
        string path = System.IO.Path.Combine(AppContext.BaseDirectory, "bench-network.txt");
        network = System.IO.File.Exists(path) ? WifiNetworkFile.Read(System.IO.File.ReadAllBytes(path), out why) : null;
        Check.That(network is not null && Encoding.ASCII.GetString(network.Name) == "Bench-Home" && Encoding.ASCII.GetString(network.Passphrase) == ModelAccessPoint.BenchPassphrase, "it names the model's network with the model's passphrase");
    }
}
