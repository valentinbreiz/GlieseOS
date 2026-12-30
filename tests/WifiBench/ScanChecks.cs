using System;
using System.Collections.Generic;
using GlieseOS.Drivers.Bench.Models;
using GlieseOS.Drivers.Wifi;

namespace GlieseOS.Tests;

/// <summary>
/// The firmware is told to look for networks: the drivers against a model of a firmware that
/// hears the networks it is told it hears (<see cref="ModelNetwork"/>). The model reports
/// them as the watch's own kernel expects them reported. Whether the watch's firmware does
/// is for the watch to say.
/// </summary>
internal static class ScanChecks
{
    /// <summary>What a scan of the model's networks finds, the strongest first: name, channel, band, signal, security, and the last byte of the address.</summary>
    private static readonly (string Name, int Channel, int Band, int Signal, string Security, byte Last)[] s_found =
    [
        ("Bench-Home", 11, 2, -48, "wpa2", 0x58),
        ("New-WPA3", 36, 5, -55, "wpa3", 0x04),
        ("Bench-Home", 100, 5, -61, "wpa2", 0x50),
        ("Both", 6, 2, -66, "wpa2/3", 0x05),
        ("Six", 5, 6, -68, "wpa3", 0x09),
        ("Open Cafe", 1, 2, -70, "open", 0x01),
        ("Both", 40, 5, -71, "wpa2/3", 0x05),
        (string.Empty, 6, 2, -75, "wpa2", 0x02),
        ("Office", 44, 5, -77, "eap", 0x06),
        ("Office-Guest", 44, 5, -78, "open", 0x06),
        ("Hotel", 149, 5, -79, "owe", 0x0B),
        ("Old-WPA", 3, 2, -80, "wpa", 0x03),
        ("Caf?? du", 13, 2, -82, "wep", 0x07),
        ("Short element", 2, 2, -84, "eap", 0x0C),
        (string.Empty, 9, 2, -85, "wpa2", 0x0A),
    ];

    /// <summary>The stages a scan names, for the model's firmware.</summary>
    private static readonly string[] s_stages =
    [
        "wl: events",
        "wl: events' mask reads 65 1A",
        "wl: up",
        "wl: scans v3, country XZ/258, 71 of caps",
        "scan: asking, layout 3",
        "scan: 15 networks, 112 ms, 19 results",
    ];

    public static void Run()
    {
        WhatIsAround();
        Layouts();
        HowEventsCome();
        WhatDoesNotCheck();
        ScansThatDoNotEnd();
        PacketsAndElements();
        Events();
        Results();
        Orders();
    }

    private static void WhatIsAround()
    {
        Check.Case("A scan of what is around");
        WifiRig rig = Scanned(null, out string? failure);
        Check.Null(failure, "the radio comes up and the scan ends");
        BcmStation station = rig.Wifi.Station!;
        WifiFirmwareModel firmware = rig.Chip.Firmware;
        Check.That(rig.Wifi.RadioFailure is null && station.IsUp && station.Scanned && station.ScanFailure is null, "which the chip says");
        Check.That(firmware.IsUp, "the model's radio was brought up");
        Check.That((firmware.EventMask[69 / 8] & (1 << (69 % 8))) != 0, "it was told to send a scan's results");
        Check.That((firmware.EventMask[54 / 8] & (1 << (54 % 8))) != 0, "and the event it had on of itself stays on");
        // The scan's results, what a join has to say of itself, and the four the firmware had on.
        int[] wanted = [0, 1, 3, 5, 6, 7, 11, 12, 16, 23, 46, 52, 54, 69, 87, 88];
        string on = string.Empty;
        for (int i = 0; i < firmware.EventMask.Length * 8; i++)
        {
            if (((firmware.EventMask[i / 8] >> (i % 8)) & 1) != 0)
            {
                on = $"{on}{(on.Length == 0 ? string.Empty : " ")}{i}";
            }
        }

        Check.Equal(string.Join(" ", wanted), on, "the events of a join are asked for too, and no other");
        Check.That(rig.Wifi.Frames!.Empty == 1 && station.BadEvents == 0, "the frame with nothing after its header, which a Pixel Watch 3's firmware sends, is no packet and no event that does not check");
        Check.Equal(3, station.ScanVersion, "the layout of a scan's order is the one the firmware said");
        Check.Equal(firmware.Capabilities, station.Capabilities, "what the firmware can do is read, without its end of line");
        Check.That(station.Can("sae") && station.Can("ap") && station.Can("scanmac"), "a capability is found: in the middle, first, last");
        Check.That(!station.Can("sa") && !station.Can("idsup") && !station.Can("ae"), "and only as a whole word");
        Check.Equal("XZ/258", station.Country, "the country and its revision, a number of four bytes");
        Check.Equal(1, firmware.ScansAsked, "one scan was ordered");
        CheckFound(station, s_found, "every network around, once, the strongest first");
        Check.That(station.Events == 19 && station.ScanEvents == 19 && station.BadEvents == 0 && station.OtherPackets == 0, $"eighteen results and the scan's end: {station.Events} events, {station.ScanEvents} of the scan, {station.BadEvents} bad");
        Check.Equal(112u, station.ScanMilliseconds, "the scan waited two milliseconds between two askings");
        Check.That(rig.Wifi.Frames!.Packets == 19 && rig.Wifi.Frames.Dropped == 0 && rig.Wifi.Frames.PacketsGivenUp == 0 && rig.Wifi.Frames.Bad == 0, "nineteen frames carried a packet, none was dropped");
        Check.Equal(0, (int)firmware.LastScanNumber, "the first scan has the number 0");
        CheckStages(rig, s_stages);
        rig.CheckClean();

        Check.Case("The networks, one by one");
        WifiNetwork home = station.Networks[0];
        Check.Equal("02:1A:2B:3C:4D:58", home.AddressText, "the access point's address");
        Check.That(home.NameBytes.Length == 10 && home.ChannelWord == 0x100B && home.Capability == 0x0011, "the name's bytes, the channel's word, the beacon's bits");
        Check.That(home.Elements.Length == 12 + 6 + 22 && home.Elements[0] == 0 && home.Elements[1] == 10, "the beacon's elements, from their first");
        Check.That(!WifiNetwork.Element(home.Elements, 48).IsEmpty && WifiNetwork.Element(home.Elements, 48).Length == 20, "the element that says how it is secured is found among them");
        Check.That(WifiNetwork.Element(home.Elements, 50).IsEmpty && WifiNetwork.Element(home.Elements, 221, [0x00, 0x50, 0xF2, 0x01]).IsEmpty, "an element it does not have is not");
        Check.Equal(0xE06A, (int)station.Networks[2].ChannelWord, "a wide channel's word names its centre");
        Check.Equal(100, station.Networks[2].Channel, "and the channel is the one the beacon is on");
        Check.That(station.Networks[7].NameBytes.Length == 0 && station.Networks[14].NameBytes.Length == 8, "a hidden name is empty, whether it has no byte or eight zeros");
        Check.That(!WifiNetwork.Element(station.Networks[11].Elements, 221, [0x00, 0x50, 0xF2, 0x01]).IsEmpty, "the first WPA's element is found by what it starts with");
        Check.That(WifiNetwork.Element([48, 20, 1, 0], 48).IsEmpty && WifiNetwork.Element([7], 7).IsEmpty && WifiNetwork.Element([], 48).IsEmpty, "elements that stop short hold nothing");

        Check.Case("A second scan");
        Check.Null(station.Scan(), "ends as the first");
        Check.Equal(2, firmware.ScansAsked, "it was ordered");
        Check.Equal(1, (int)firmware.LastScanNumber, "with the next number");
        CheckFound(station, s_found, "the same networks, not twice");
        Check.Equal(38, station.ScanEvents, "from nineteen more events");
        rig.CheckClean();

        Check.Case("A scan once the networks are gone");
        firmware.Air.Clear();
        Check.Null(station.Scan(), "ends");
        Check.That(station.Networks.Count == 0 && station.Scanned, "with none of the networks of the scan before");
        rig.CheckClean();

        Check.Case("A scan with nothing around");
        rig = Scanned(r => r.Chip.Firmware.Air.Clear(), out failure);
        Check.Null(failure, "ends");
        Check.That(rig.Wifi.Station!.Networks.Count == 0 && rig.Wifi.Station.Scanned && rig.Wifi.Station.ScanEvents == 1, "with no network, from the one event that says it is over");
        Check.Equal(1, Program.Count(rig, "scan: 0 networks, 4 ms, 1 results"), "which is said");
        rig.CheckClean();

        Check.Case("A scan before the firmware runs");
        rig = WifiRig.Found();
        Check.Fails(rig.Wifi.LookForNetworks(), "no firmware running", "is refused by the driver");
        Check.That(rig.Wifi.Station is null && rig.Wifi.RadioFailure is null, "and nothing is asked of the chip");
        rig.CheckClean();
    }

    private static void Layouts()
    {
        Check.Case("A firmware that takes the first layout of a scan's order");
        WifiRig rig = Scanned(r => r.Chip.Firmware.ScanVersion = 0, out string? failure);
        Check.Null(failure, "the scan ends");
        Check.Equal(0, rig.Wifi.Station!.ScanVersion, "the firmware said nothing of a version");
        CheckFound(rig.Wifi.Station, s_found, "and the order in the first layout finds the networks");
        Check.Equal(1, Program.Count(rig, "scan: asking, layout 0"), "which is said");
        Check.That(!rig.Log.Mentions("scan_ver"), "a firmware that does not know the question is not a failure to name");
        rig.CheckClean();

        Check.Case("A firmware that takes the second version");
        rig = Scanned(r => r.Chip.Firmware.ScanVersion = 2, out failure);
        Check.Null(failure, "the scan ends");
        Check.Equal(2, rig.Wifi.Station!.ScanVersion, "the version is the firmware's");
        CheckFound(rig.Wifi.Station, s_found, "and the networks are found");
        rig.CheckClean();

        Check.Case("A firmware of a version nobody knows");
        rig = Scanned(r => r.Chip.Firmware.ScanVersion = 4, out failure);
        Check.Fails(failure, "scans of version 4 are not known", "no scan is ordered in a layout that is a guess");
        Check.That(rig.Chip.Firmware.ScansAsked == 0 && rig.Wifi.RadioFailure == failure, "none was");
        Check.That(rig.Wifi.Station!.IsUp, "the radio is up all the same");
        rig.CheckClean();

        Check.Case("A network in the newest layout");
        rig = Scanned(r => r.Chip.Firmware.NetworkVersion = 114, out failure);
        Check.Null(failure, "the scan ends");
        CheckFound(rig.Wifi.Station!, s_found, "the elements are read where each network says they are");
        rig.CheckClean();
    }

    private static void HowEventsCome()
    {
        Check.Case("A firmware that answers about its mask of events as the kernel sources have it");
        WifiRig byTheBook = Scanned(
            r =>
            {
                r.Chip.Firmware.AnswersMaskByTheSources = true;
                r.Chip.Firmware.EmptyFrames = 0;
            },
            out string? none);
        Check.Null(none, "the scan ends");
        Check.Equal(0, Program.Count(byTheBook, "wl: events' mask reads 65 1A"), "nothing is said of its mask");
        Check.That(byTheBook.Wifi.Frames!.Empty == 0 && byTheBook.Wifi.Frames.Packets == 19, "and no frame is counted as carrying nothing");
        CheckFound(byTheBook.Wifi.Station!, s_found, "the networks are the same");
        byTheBook.CheckClean();

        Check.Case("Three frames with nothing after their header");
        WifiRig empty = Scanned(r => r.Chip.Firmware.EmptyFrames = 3, out none);
        Check.Null(none, "the scan ends");
        Check.That(empty.Wifi.Frames!.Empty == 3 && empty.Wifi.Frames.Packets == 19 && empty.Wifi.Station!.BadEvents == 0, "each is counted, and none as a packet or as an event that does not check");
        empty.CheckClean();

        Check.Case("Events with words before their packet");
        WifiRig rig = Scanned(r => r.Chip.Firmware.WordsBeforePacket = 2, out string? failure);
        Check.Null(failure, "the scan ends");
        CheckFound(rig.Wifi.Station!, s_found, "the packet is read where the four bytes say it starts");
        rig.CheckClean();

        Check.Case("Events in frames of the data kind");
        rig = Scanned(r => r.Chip.Firmware.EventsAsData = true, out failure);
        Check.Null(failure, "the scan ends");
        CheckFound(rig.Wifi.Station!, s_found, "an event is told by its packet's type, not by its frame's kind");
        rig.CheckClean();

        Check.Case("Events in frames whose content starts further in");
        rig = Scanned(r => r.Chip.Firmware.AnswerOffset = 20, out failure);
        Check.Null(failure, "the scan ends");
        CheckFound(rig.Wifi.Station!, s_found, "the packet is read where the frame says it starts");
        rig.CheckClean();

        Check.Case("Other things between two results");
        rig = Scanned(r => r.Chip.Firmware.SendsOtherThings = true, out failure);
        Check.Null(failure, "the scan ends");
        BcmStation station = rig.Wifi.Station!;
        CheckFound(station, s_found, "with the same networks");
        Check.That(station.Events == 38 && station.ScanEvents == 19, $"an event of another kind is read and passed over: {station.Events} events, {station.ScanEvents} of the scan");
        Check.Equal(19, station.OtherPackets, "a packet of the network's is counted and dropped");
        Check.Equal(19, rig.Wifi.Frames!.Dropped, "a frame of a kind nothing reads is taken out of the queue");
        Check.Equal("F:1C F:1C F:1C", rig.Wifi.Frames.DroppedSaid, "and the kind and the length of the first three are kept");
        Check.That(rig.Wifi.Frames.Groups == 0 && rig.Wifi.Frames.GroupsBad == 0, "none is taken for a group");
        Check.Equal(0, station.BadEvents, "none of them is an event that does not check");
        rig.CheckClean();

        Check.Case("Results that come slowly");
        rig = Scanned(r => r.Chip.Firmware.ReadsBetweenResults = 40, out failure);
        Check.Null(failure, "the scan ends");
        CheckFound(rig.Wifi.Station!, s_found, "with every network");
        Check.Equal(1518u, rig.Wifi.Station!.ScanMilliseconds, "after as long as they took");
        rig.CheckClean();

        Check.Case("What is signalled not read once during a scan");
        rig = WifiRig.Found();
        Check.Null(rig.Wifi.StartFirmware(WifiRig.Firmware()), "the firmware runs");
        rig.Controller.FailArgument = FirmwareChecks.SignalsRead;
        rig.Controller.FailArgumentSkips = 30;
        Check.Null(rig.Wifi.LookForNetworks(), "the scan ends all the same");
        CheckFound(rig.Wifi.Station!, s_found, "with every network");
        Check.That(rig.Wifi.Frames!.RegisterFailures == 1 && rig.Bus.Host.Failures == 1, "the one command lost is counted");
        rig.CheckClean();
    }

    private static void WhatDoesNotCheck()
    {
        Check.Case("Two events whose length does not check");
        WifiRig rig = Scanned(r => r.Chip.Firmware.EventsToSpoil = 2, out string? failure);
        Check.Null(failure, "the scan ends");
        BcmStation station = rig.Wifi.Station!;
        Check.That(station.BadEvents == 2 && station.ScanEvents == 17, $"the two are counted and dropped, as the watch's own kernel drops them: {station.BadEvents} bad, {station.ScanEvents} of the scan");
        Check.That(station.Networks.Count == 14 && station.Networks[0].Signal == -48, "the networks they named are missing: the other time the first was heard is kept");
        for (int i = 0; i < station.Networks.Count; i++)
        {
            Check.That(station.Networks[i].Name != "Open Cafe", $"network {i} is not the one that was lost");
        }

        Check.Equal(1, Program.Count(rig, "scan: 14 networks, 112 ms, 17 results"), "the scan says what it kept");
        Check.Equal(1, Program.Count(rig, "scan: 2 did not check (length 221 in 235)"), "and what it did not, with the last one's lengths");
        rig.CheckClean();

        Check.Case("A result of another scan");
        rig = Scanned(r => r.Chip.Firmware.ResultsOfAnotherScan = 2, out failure);
        Check.Null(failure, "the scan ends");
        station = rig.Wifi.Station!;
        Check.That(station.BadEvents == 2 && station.ScanEvents == 19 && station.Networks.Count == 14, "is dropped, as the watch's own kernel drops it");
        Check.Equal("scan 1, not 0", station.LastBad, "and named");
        Check.Null(station.Scan(), "the next scan ends");
        CheckFound(station, s_found, "and takes the results that have its own number");
        rig.CheckClean();

        Check.Case("A packet that is too short to be one");
        rig = Scanned(null, out failure, r => r.Chip.Firmware.EventBefore = 40);
        Check.Null(failure, "the scan ends");
        Check.That(rig.Wifi.Station!.BadEvents == 1 && rig.Wifi.Station.LastBad == "link version 0", "it is counted with what it failed on");
        CheckFound(rig.Wifi.Station, s_found, "and the networks are found");
        rig.CheckClean();
    }

    private static void ScansThatDoNotEnd()
    {
        Check.Case("A firmware that refuses the scan");
        WifiRig rig = Scanned(r => r.Chip.Firmware.RefusesScan = true, out string? failure);
        Check.Fails(failure, "escan: refused (-16)", "the scan stops with what the firmware said");
        Check.That(rig.Wifi.RadioFailure == failure && rig.Wifi.Station!.ScanFailure == failure && !rig.Wifi.Station.Scanned, "which the chip keeps");
        Check.That(rig.Wifi.Station!.Networks.Count == 0 && rig.Wifi.FirmwareRuns && rig.Wifi.FirmwareFailure is null, "no network, and a firmware that still runs");
        Check.That(rig.Log.Mentions("fw: ran, flags 1 id B0B0CAFE"), "what the firmware left in memory is said");
        rig.CheckClean();

        Check.Case("A scan that never ends");
        rig = Scanned(r => r.Chip.Firmware.NeverEndsScan = true, out failure);
        Check.Fails(failure, "the scan was not over after 12000 ms", "the scan is given its time and no more");
        CheckFound(rig.Wifi.Station!, s_found, "the networks found until then are kept");
        Check.That(!rig.Wifi.Station!.Scanned && rig.Wifi.Station.ScanFailure == failure && rig.Wifi.RadioFailure == failure, "but the scan is not said to have ended, and why is kept");
        rig.Chip.Firmware.NeverEndsScan = false;
        rig.Chip.Firmware.Air.Clear();
        Check.Null(rig.Wifi.Station.Scan(), "a scan that ends after it");
        Check.That(rig.Wifi.Station.Scanned && rig.Wifi.Station.ScanFailure is null, "is said to have, with nothing left of the one before");
        Check.Equal(1, Program.Count(rig, "scan: 15 networks, 12000 ms, 18 results"), "which the log says");
        rig.CheckClean();

        Check.Case("A scan the firmware gives up");
        rig = Scanned(r => r.Chip.Firmware.AbortsScanAfter = 4, out failure);
        Check.Fails(failure, "the firmware gave the scan up", "the scan stops");
        Check.That(rig.Wifi.Station!.Networks.Count == 4 && rig.Wifi.Station.Networks[0].Signal == -60, "with the networks of the four results that came");
        rig.CheckClean();

        Check.Case("A firmware whose events were never asked for");
        rig = WifiRig.Found();
        Check.Null(rig.Wifi.StartFirmware(WifiRig.Firmware()), "the firmware runs");
        BcmStation station = rig.Wifi.Station!;
        Check.Null(station.Start(), "the radio comes up");
        Array.Clear(rig.Chip.Firmware.EventMask);
        Check.Fails(station.Scan(), "the scan was not over after 12000 ms", "a scan whose results are not sent is not waited for further");
        Check.That(station.Networks.Count == 0 && station.Events == 0, "and found nothing");
        rig.CheckClean();
    }

    /// <summary>Packets that nobody takes, and how a beacon's elements are read.</summary>
    private static void PacketsAndElements()
    {
        Check.Case("More packets than are kept");
        WifiRig rig = WifiRig.Found();
        Check.Null(rig.Wifi.StartFirmware(WifiRig.Firmware()), "the firmware runs");
        Check.Null(rig.Wifi.Station!.Start(), "the radio comes up");
        WifiFirmwareModel firmware = rig.Chip.Firmware;
        firmware.Air.Clear();
        for (int i = 0; i < 80; i++)
        {
            firmware.Air.Add(new ModelNetwork([(byte)'n', (byte)('0' + (i / 10)), (byte)('0' + (i % 10))], (byte)i, ModelNetwork.On2 | 1, (short)-i, ModelNetwork.AccessPoint, []));
        }

        firmware.ReadsBetweenResults = 1;
        BcmFrames frames = rig.Wifi.Frames!;
        Check.Null(new BcmControl(frames, rig.Delay).Set(BcmScan.Variable, BcmScan.Order(3, 7)), "a scan is ordered, and nobody takes its results");
        for (int i = 0; i < 200; i++)
        {
            frames.Poll();
        }

        Check.That(frames.Packets == 81 && frames.PacketsGivenUp == 17, $"eighty results and the end are read, and the oldest given up past sixty-four: {frames.Packets} read, {frames.PacketsGivenUp} given up");
        int taken = 0;
        byte[]? first = null;
        for (byte[]? packet = frames.TakePacket(); packet is not null; packet = frames.TakePacket())
        {
            first ??= packet;
            taken++;
        }

        Check.Equal(64, taken, "sixty-four are left to take");
        BcmEvent? oldest = BcmEvent.Read(first, out _, out _);
        WifiNetwork? kept = oldest is null ? null : BcmScan.Network(oldest.Data, 7, out _);
        Check.That(kept is not null && kept.Name == "n17", "the oldest of them is the eighteenth");
        rig.CheckClean();

        Check.Case("How a network is secured, from its beacon");
        Check.Equal("wpa2", Secured(ModelNetwork.Newer(4)), "a passphrase with fast roaming");
        Check.Equal("wpa2", Secured(ModelNetwork.Newer(6)), "a passphrase with the newer hash");
        Check.Equal("wpa3", Secured(ModelNetwork.Newer(9)), "WPA3 with fast roaming");
        Check.Equal("eap", Secured(ModelNetwork.Newer(3)), "an account with fast roaming");
        Check.Equal("eap", Secured(ModelNetwork.Newer(5)), "an account with the newer hash");
        Check.Equal("wpa2/3", Secured(ModelNetwork.Newer(1, 8, 2)), "an account, WPA3 and a passphrase: the passphrase is what a watch has");
        Check.Equal("?", Secured(ModelNetwork.Newer(7)), "a way this driver does not know");
        Check.Equal("?", Secured(ModelNetwork.Newer()), "an element that names no way though it has room for one");
        Check.Equal("?", Secured([48, 20, 1, 0, 0x00, 0x0F, 0xAC, 4, 1, 0, 0x00, 0x0F, 0xAC, 4, 1, 0, 0x00, 0x50, 0xF2, 2, 0, 0]), "a way of another maker");
        Check.Equal("wpa2", Secured([48, 24, 1, 0, 0x00, 0x0F, 0xAC, 4, 2, 0, 0x00, 0x0F, 0xAC, 4, 0x00, 0x0F, 0xAC, 2, 1, 0, 0x00, 0x0F, 0xAC, 2, 0, 0]), "two ciphers for what is sent to one, then a passphrase");
        Check.Equal("wpa2", Secured([48, 14, 1, 0, 0x00, 0x0F, 0xAC, 4, 0, 0, 1, 0, 0x00, 0x0F, 0xAC, 2]), "no cipher for what is sent to one, then a passphrase: the ways are found by the count before them");
        Check.Equal("eap", Secured([48, 12, 1, 0, 0x00, 0x0F, 0xAC, 4, 1, 0, 0x00, 0x0F, 0xAC, 4]), "an element that stops before the ways means an account");
        Check.Equal("eap", Secured([48, 6, 1, 0, 0x00, 0x0F, 0xAC, 4]), "and so does one that stops before the ciphers for one");
        Check.Equal("wpa2", Secured([48, 18, 1, 0, 0x00, 0x0F, 0xAC, 4, 1, 0, 0x00, 0x0F, 0xAC, 4, 2, 0, 0x00, 0x0F, 0xAC, 2]), "a way that is there is read though the count names one more");
        Check.Equal("wep", Secured([221, 7, 0x00, 0x50, 0xF2, 0x02, 1, 1, 0]), "an element of Microsoft's that is not the first WPA's says nothing of security");
        Check.Equal("wpa", Secured([221, 7, 0x00, 0x50, 0xF2, 0x02, 1, 1, 0, .. ModelNetwork.First()]), "the first WPA's element is found after it");
        Check.Equal("wpa2", Secured([.. ModelNetwork.First(), .. ModelNetwork.Newer(2)]), "a network with both elements is taken by the newer");
        Check.Equal("wep", Secured([48, 40, 1, 0]), "an element longer than what is left is not one");
        Check.Equal("open", new WifiNetwork([], new byte[6], 0x1001, 0, -50, 0x0001, []).SecurityText, "a beacon with no element and no encryption");
    }

    /// <summary>The security a driver reads of a beacon that encrypts and has these elements.</summary>
    private static string Secured(byte[] elements)
    {
        return new WifiNetwork([(byte)'x'], new byte[6], 0x1001, 0, -50, 0x0011, elements).SecurityText;
    }

    /// <summary>What a packet is read as, byte for byte.</summary>
    private static void Events()
    {
        Check.Case("An event, read out of its packet");
        byte[] data = [0xA1, 0xA2, 0xA3, 0xA4, 0xA5];
        byte[] packet = Packet(data, words: 0);
        BcmEvent? read = BcmEvent.Read(packet, out bool isEvent, out string why);
        Check.That(read is not null && isEvent && why.Length == 0, "is one");
        Check.That(read!.Number == 0x01020345 && read.Status == 0x0A0B0C0D && read.Reason == 0x11121314 && read.Authentication == 0x21222324, "its number, how it went, why, and the authentication, the high byte first");
        Check.That(read.Flags == 0x3132 && read.Interface == 7, "its flags and its interface");
        Check.That(read.Address.AsSpan().SequenceEqual(new byte[] { 0x41, 0x42, 0x43, 0x44, 0x45, 0x46 }), "the address it is about");
        Check.That(read.Data.AsSpan().SequenceEqual(data), "what it carries, without the two bytes after");

        read = BcmEvent.Read(Packet(data, words: 3), out isEvent, out why);
        Check.That(read is not null && read.Number == 0x01020345 && read.Data.Length == 5, "the same after three words");

        packet = Packet(data, words: 0);
        packet[0] = 0x10;
        packet[3] = 9;
        read = BcmEvent.Read(packet, out isEvent, out why);
        Check.That(read is not null && read.Data.Length == 5, "the older four bytes have no word after them, whatever their last byte");

        Check.Case("Packets that are no event");
        packet = Packet(data, words: 0);
        packet[4 + 12] = 0x08;
        packet[4 + 13] = 0x00;
        Check.That(BcmEvent.Read(packet, out isEvent, out why) is null && !isEvent && why.Length == 0, "a packet of another type is the network's, and fails on nothing");
        Check.That(BcmEvent.Read(new byte[18], out isEvent, out why) is null && !isEvent && why == "link version 0", "four bytes of an unknown version");
        Check.That(BcmEvent.Read([0x20, 0, 0], out isEvent, out why) is null && why == "3 bytes", "fewer than four bytes");
        Check.That(BcmEvent.Read([0x20, 0, 0, 4, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10], out isEvent, out why) is null && !isEvent && why == "14 bytes, packet at 20", "words that go past the end");
        Check.That(BcmEvent.Read(packet.AsSpan(0, 4 + 13), out isEvent, out why) is null && why == "17 bytes, packet at 4", "a packet with no room for its type");

        Check.Case("Events the watch's own kernel would drop");
        Spoiled(data, (ref byte[] p) => Array.Resize(ref p, 4 + 40), "40 bytes", "one that stops before the event's own bytes");
        Spoiled(data, (ref byte[] p) => p[4 + 14] = 0x00, "kind 1 1", "another kind");
        Spoiled(data, (ref byte[] p) => p[4 + 23] = 2, "kind 8001 2", "a packet of Broadcom's that is no event");
        Spoiled(data, (ref byte[] p) => p[4 + 20] = 0x11, "kind 8001 1", "another maker");
        Spoiled(data, (ref byte[] p) => p[4 + 17]++, "length 62 in 79", "a length that names one byte more");
        Spoiled(data, (ref byte[] p) => p[4 + 17]--, "length 60 in 79", "or one less");
        Spoiled(data, (ref byte[] p) => p[4 + 47] = 6, "carries 6 in 79", "more carried than the packet has room for");
        Spoiled(data, (ref byte[] p) => p[4 + 47] = 4, "carries 4 in 79", "or less");
        Spoiled(data, (ref byte[] p) => p[4 + 44] = 0x80, "carries 2147483653 in 79", "or a length no packet has");
    }

    /// <summary>What a scan's result is read as, byte for byte.</summary>
    private static void Results()
    {
        Check.Case("A result, read out of its event");
        byte[] elements = [0, 3, (byte)'a', (byte)'b', (byte)'c', 48, 2, 1, 0];
        byte[] result = Result(elements, extra: 0);
        WifiNetwork? network = BcmScan.Network(result, 0x0102, out string why);
        Check.That(network is not null && why.Length == 0, "is a network");
        Check.That(network!.Name == "abc" && network.AddressText == "51:52:53:54:55:56", "its name and its access point's address");
        Check.That(network.ChannelWord == 0xD024 && network.Channel == 36 && network.Band == 5, "its channel, from the word when the firmware names no other");
        Check.That(network.Signal == -200 && network.Capability == 0x0411, "its signal, a negative number of 16 bits, and the beacon's bits");
        Check.That(network.Elements.AsSpan().SequenceEqual(elements), "the beacon's elements, all of them");

        network = BcmScan.Network(Result(elements, extra: 20), 0x0102, out why);
        Check.That(network is not null && network.Elements.AsSpan().SequenceEqual(elements), "the same when the network is longer before its elements");

        byte[] longer = new byte[result.Length + 6];
        result.CopyTo(longer, 0);
        network = BcmScan.Network(longer, 0x0102, out why);
        Check.That(network is not null && network.Elements.Length == elements.Length, "and when the event carries more than the result's length");

        Check.Case("Results the watch's own kernel would drop");
        Dropped(elements, (ref byte[] r) => Array.Resize(ref r, 143), 0x0102, "143 bytes", "one too short for a network");
        Dropped(elements, (ref byte[] r) => r[0]++, 0x0102, "length 154 in 153", "a length past what the event carries");
        Dropped(elements, (ref byte[] r) => { r[0] = 143; }, 0x0102, "length 143 in 153", "a length too short for a network");
        Dropped(elements, (ref byte[] r) => { r[2] = 2; }, 0x0102, "length 131225 in 153", "a length no result has");
        Dropped(elements, (ref byte[] r) => { }, 0x0103, "scan 258, not 259", "the number of another scan");
        Dropped(elements, (ref byte[] r) => r[10] = 2, 0x0102, "2 networks", "more than one network");
        Dropped(elements, (ref byte[] r) => r[10] = 0, 0x0102, "0 networks", "or none");
        Dropped(elements, (ref byte[] r) => r[12 + 4]--, 0x0102, "network of 140 in 141", "a network whose length is not the result's");
        Dropped(elements, (ref byte[] r) => r[12 + 18] = 33, 0x0102, "name 33, elements 9 at 132 in 141", "a name longer than a name is");
        Dropped(elements, (ref byte[] r) => r[12 + 116] = 131, 0x0102, "name 3, elements 9 at 131 in 141", "elements that start inside the network's own fields");
        Dropped(elements, (ref byte[] r) => r[12 + 120] = 10, 0x0102, "name 3, elements 10 at 132 in 141", "elements that go past the network's end");
        Dropped(elements, (ref byte[] r) => r[12 + 123] = 0x80, 0x0102, "name 3, elements 2147483657 at 132 in 141", "elements of a length no network has");

        Check.Case("A network between two laptops");
        result = Result(elements, extra: 0);
        result[12 + 16] |= 0x02;
        Check.That(BcmScan.Network(result, 0x0102, out why) is null && why.Length == 0, "is no result, and fails on nothing");
    }

    /// <summary>The order of a scan, byte for byte, in each layout.</summary>
    private static void Orders()
    {
        Check.Case("The order of a scan in the first layout");
        byte[] expected = new byte[72];
        expected[0] = 1;
        expected[4] = 1;
        expected[6] = 0x34;
        expected[7] = 0x12;
        Fill(expected, 8 + 36, 6);
        expected[8 + 42] = 2;
        Fill(expected, 8 + 44, 16);
        Check.That(BcmScan.Order(0, 0x1234).AsSpan().SequenceEqual(expected), "version 1, start, the scan's number; any network, everyone's address, the firmware's own times, every channel");

        Check.Case("The order of a scan in the newer layout");
        expected = new byte[80];
        expected[0] = 3;
        expected[4] = 1;
        expected[6] = 0x34;
        expected[7] = 0x12;
        expected[8] = 3;
        expected[8 + 2] = 72;
        Fill(expected, 8 + 40, 6);
        expected[8 + 46] = 2;
        expected[8 + 47] = 2;
        Fill(expected, 8 + 52, 16);
        Check.That(BcmScan.Order(3, 0x1234).AsSpan().SequenceEqual(expected), "its version twice, its length, and the networks beacons say are on 6 GHz");
        expected[0] = 2;
        expected[8] = 2;
        Check.That(BcmScan.Order(2, 0x1234).AsSpan().SequenceEqual(expected), "the same in the second version, but for the version");
    }

    /// <summary>A rig whose firmware runs and was told to look for networks.</summary>
    /// <param name="setUp">What is set on the models once the chip is read.</param>
    /// <param name="beforeAll">What is set on the models before anything starts.</param>
    private static WifiRig Scanned(Action<WifiRig>? setUp, out string? failure, Action<WifiRig>? beforeAll = null)
    {
        WifiRig rig = WifiRig.Found(beforeAll);
        setUp?.Invoke(rig);
        Check.Null(rig.Wifi.StartFirmware(WifiRig.Firmware()), "the firmware runs");
        failure = rig.Wifi.LookForNetworks();
        return rig;
    }

    private static void CheckFound(BcmStation station, (string Name, int Channel, int Band, int Signal, string Security, byte Last)[] expected, string what)
    {
        List<WifiNetwork> found = station.Networks;
        Check.Equal(expected.Length, found.Count, $"{what}: how many");
        for (int i = 0; i < expected.Length && i < found.Count; i++)
        {
            WifiNetwork n = found[i];
            string read = $"\"{n.Name}\" {n.Channel} {n.Band} {n.Signal} {n.SecurityText} {n.Address[5]:X2}";
            string wanted = $"\"{expected[i].Name}\" {expected[i].Channel} {expected[i].Band} {expected[i].Signal} {expected[i].Security} {expected[i].Last:X2}";
            Check.Equal(wanted, read, $"{what}: network {i}");
        }
    }

    /// <summary>Checks the log ends with the stages a scan names, in their order.</summary>
    private static void CheckStages(WifiRig rig, string[] stages)
    {
        List<string> lines = rig.Log.Lines;
        int first = lines.Count - stages.Length;
        Check.That(first >= 0, "the scan named its stages");
        for (int i = 0; i < stages.Length && first >= 0; i++)
        {
            Check.Equal(stages[i], lines[first + i], $"stage {i} of the scan");
        }
    }

    /// <summary>An event's packet with every field another value, written here byte by byte and not by the model.</summary>
    private static byte[] Packet(byte[] data, int words)
    {
        int start = 4 + (words * 4);
        byte[] packet = new byte[start + 72 + data.Length + 2];
        packet[0] = 0x20;
        packet[3] = (byte)words;
        for (int i = 4; i < start; i++)
        {
            packet[i] = 0xCC;
        }

        Span<byte> p = packet.AsSpan(start);
        p[12] = 0x88;
        p[13] = 0x6C;
        p[14] = 0x80;
        p[15] = 0x01;
        int counted = p.Length - 18;
        p[16] = (byte)(counted >> 8);
        p[17] = (byte)counted;
        p[19] = 0x00;
        p[20] = 0x10;
        p[21] = 0x18;
        p[23] = 1;
        p[25] = 2;
        new byte[] { 0x31, 0x32, 0x01, 0x02, 0x03, 0x45, 0x0A, 0x0B, 0x0C, 0x0D, 0x11, 0x12, 0x13, 0x14, 0x21, 0x22, 0x23, 0x24 }.CopyTo(p.Slice(26));
        p[47] = (byte)data.Length;
        new byte[] { 0x41, 0x42, 0x43, 0x44, 0x45, 0x46 }.CopyTo(p.Slice(48));
        p[70] = 7;
        data.CopyTo(p.Slice(72));
        return packet;
    }

    /// <summary>Checks an event's packet with one thing changed is dropped, and for what.</summary>
    private static void Spoiled(byte[] data, SpoilPacket spoil, string why, string what)
    {
        byte[] packet = Packet(data, words: 0);
        spoil(ref packet);
        BcmEvent? read = BcmEvent.Read(packet, out bool isEvent, out string said);
        Check.That(read is null && isEvent, $"{what}: dropped as an event that does not check");
        Check.Equal(why, said, $"{what}: named");
    }

    /// <summary>A scan's result with every field another value, written here byte by byte and not by the model.</summary>
    private static byte[] Result(byte[] elements, int extra)
    {
        int network = 132 + extra + elements.Length;
        byte[] result = new byte[12 + network];
        result[0] = (byte)result.Length;
        result[4] = 109;
        result[8] = 0x02;
        result[9] = 0x01;
        result[10] = 1;
        Span<byte> n = result.AsSpan(12);
        n[0] = 109;
        n[4] = (byte)network;
        new byte[] { 0x51, 0x52, 0x53, 0x54, 0x55, 0x56 }.CopyTo(n.Slice(8));
        n[16] = 0x11;
        n[17] = 0x04;
        n[18] = 3;
        n[19] = (byte)'a';
        n[20] = (byte)'b';
        n[21] = (byte)'c';
        n[72] = 0x24;
        n[73] = 0xD0;
        n[78] = 0x38;
        n[79] = 0xFF;
        n[116] = (byte)(132 + extra);
        n[120] = (byte)elements.Length;
        for (int i = 0; i < extra; i++)
        {
            n[132 + i] = 0xEE;
        }

        elements.CopyTo(n.Slice(132 + extra));
        return result;
    }

    /// <summary>Checks a result with one thing changed is dropped, and for what.</summary>
    private static void Dropped(byte[] elements, SpoilPacket spoil, ushort number, string why, string what)
    {
        byte[] result = Result(elements, extra: 0);
        spoil(ref result);
        WifiNetwork? network = BcmScan.Network(result, number, out string said);
        Check.That(network is null, $"{what}: dropped");
        Check.Equal(why, said, $"{what}: named");
    }

    private static void Fill(byte[] bytes, int at, int count)
    {
        for (int i = 0; i < count; i++)
        {
            bytes[at + i] = 0xFF;
        }
    }

    private delegate void SpoilPacket(ref byte[] packet);
}
