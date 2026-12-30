using System;
using System.Collections.Generic;
using System.Text;
using GlieseOS.Drivers.Bench.Models;
using GlieseOS.Drivers.Wifi;
using GlieseOS.Drivers.Wifi.Wpa;

namespace GlieseOS.Tests;

/// <summary>
/// The station once it is on a network: its packets go out and come in through the chip, the
/// key of what is broadcast changes under way, and the network can end. The kernel's own
/// stack and its card (WifiInterface) are not here: the kernel's bench runs them.
/// </summary>
internal static class NetworkChecks
{
    private const ushort NewKey = 0x1382;

    /// <summary>The argument of the command that writes a packet of sixty bytes: ninety-six with its headers and what fills it up, to function 2.</summary>
    private const uint PacketWrite = 0xA5000060;

    public static void Run()
    {
        PacketsBothWays();
        ManyPackets();
        NewBroadcastKeys();
        BroadcastKeysNotTaken();
        BroadcastKeysTooEarly();
        Ends();
        PacketsThatWait();
    }

    /// <summary>A station on the bench's network, and the list its packets are handed to.</summary>
    private static WifiRig On(out List<byte[]> handed, Action<WifiRig>? setUp = null)
    {
        WifiRig rig = JoinChecks.Joined(setUp, out string? failure);
        Check.Null(failure, "the watch is on the network");
        handed = [];
        return rig;
    }

    /// <summary>Serves the station as the kernel's worker does, and gives back what ended it.</summary>
    private static string? Serve(WifiRig rig, List<byte[]> handed, int passes = 40)
    {
        for (int i = 0; i < passes; i++)
        {
            string? ended = rig.Wifi.Serve(packet => handed.Add(packet.ToArray()));
            if (ended is not null)
            {
                return ended;
            }

            rig.Delay.Wait(1000);
        }

        return null;
    }

    private static byte[] Packet(WifiRig rig, int length, byte seed = 1)
    {
        byte[] packet = new byte[length];
        rig.Chip.Firmware.Router.HardwareAddress.CopyTo(packet, 0);
        rig.Wifi.Address.CopyTo(packet, 6);
        packet[12] = 0x88;
        packet[13] = 0xB5;
        for (int i = 14; i < length; i++)
        {
            packet[i] = (byte)((i * 7) + seed);
        }

        return packet;
    }

    /// <summary>A question for the address of the router's, as a station asks it.</summary>
    private static byte[] Question(WifiRig rig)
    {
        ModelRouter router = rig.Chip.Firmware.Router;
        return
        [
            0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, .. rig.Wifi.Address, 0x08, 0x06,
            0, 1, 8, 0, 6, 4, 0, 1, .. rig.Wifi.Address, .. router.GivenAddress, 0, 0, 0, 0, 0, 0, .. router.OwnAddress,
        ];
    }

    private static void PacketsBothWays()
    {
        Check.Case("Packets to the network and back");
        WifiRig rig = On(out List<byte[]> handed);
        BcmStation station = rig.Wifi.Station!;
        WifiFirmwareModel firmware = rig.Chip.Firmware;
        Check.That(station.IsOn && station.CanSend && station.PacketsSent == 0 && station.PacketsHanded == 0, "the station is on, can send, and nothing was yet");
        Check.Null(Serve(rig, handed), "it is served with nothing to take");
        Check.Equal(0, handed.Count, "and nothing is handed over");

        byte[] question = Question(rig);
        Check.That(station.Send(question), "a question goes to everyone");
        Check.Null(Serve(rig, handed), "the station is served");
        ModelRouter router = firmware.Router;
        Check.That(router.AddressQuestions == 1 && handed.Count == 1, $"the router answers it: {handed.Count} handed over");
        byte[] expected = [.. rig.Wifi.Address, .. router.HardwareAddress, 0x08, 0x06, 0, 1, 8, 0, 6, 4, 0, 2, .. router.HardwareAddress, .. router.OwnAddress, .. rig.Wifi.Address, .. router.GivenAddress];
        Check.Equal(Convert.ToHexString(expected), handed.Count == 0 ? string.Empty : Convert.ToHexString(handed[0]), "the answer, from the address it goes to up to its last byte");

        // Each length of a packet, whatever the bus fills it up to, arrives as it was sent.
        bool whole = true;
        int empty = rig.Wifi.Frames!.Empty;
        int[] lengths = [14, 15, 42, 47, 48, 49, 60, 63, 64, 65, 255, 256, 495, 496, 497, 511, 512, 513, 1008, 1024, 1513, 1514];
        foreach (int length in lengths)
        {
            byte[] sent = Packet(rig, length, (byte)length);
            int before = router.Others.Count;
            whole &= station.Send(sent) && router.Others.Count == before + 1 && router.Others[before].AsSpan().SequenceEqual(sent);
            Serve(rig, handed, 2);
        }

        Check.That(whole, $"packets of {lengths.Length} lengths, from 14 bytes to 1514, leave as they were given");
        Check.That(rig.Wifi.Frames.Empty > empty, "the frames with nothing in them, which only say that more can go, are not handed over");
        handed.Clear();
        foreach (int length in lengths)
        {
            byte[] came = Packet(rig, length, (byte)(length + 3));
            firmware.FromNetwork(came);
        }

        Check.Null(Serve(rig, handed, 200), "the station is served");
        whole = handed.Count == lengths.Length;
        for (int i = 0; i < handed.Count && whole; i++)
        {
            whole = handed[i].AsSpan().SequenceEqual(Packet(rig, lengths[i], (byte)(lengths[i] + 3)));
        }

        Check.That(whole, $"and the same lengths come as the network sent them, in their order: {handed.Count}");
        Check.That(station.PacketsSent == 1 + lengths.Length && station.PacketsHanded == 1 + lengths.Length && station.PacketsLost == 0, $"each is counted: {station.PacketsSent} out, {station.PacketsHanded} in, {station.PacketsLost} lost");
        Check.Equal(firmware.NetworkPackets, station.PacketsSent, "the firmware took as many");
        rig.CheckClean();

        Check.Case("Packets with words before them, on a network");
        rig = On(out handed, r => r.Chip.Firmware.WordsBeforePacket = 2);
        Check.That(rig.Wifi.Station!.Send(Question(rig)), "a question goes out");
        Check.Null(Serve(rig, handed), "the station is served");
        Check.That(handed.Count == 1 && handed[0].Length == 42 && handed[0][12] == 0x08 && handed[0][13] == 0x06, "the answer is handed over from where its packet starts");
        rig.CheckClean();

        Check.Case("A station that is on no network");
        rig = WifiRig.Found();
        Check.Fails(rig.Wifi.Serve(_ => { }), "no firmware running", "a chip with no firmware is not served");
        Check.Null(rig.Wifi.StartFirmware(WifiRig.Firmware()), "the firmware runs");
        Check.Null(rig.Wifi.LookForNetworks(), "the scan ends");
        Check.That(!rig.Wifi.Station!.IsOn && !rig.Wifi.Station.CanSend, "a station that joined nothing is not on, and cannot send");
        Check.Fails(rig.Wifi.Serve(_ => { }), "on no network", "nor is it served");
        Check.That(!rig.Wifi.Station.Send(Packet(rig, 60)) && rig.Wifi.Station.PacketsLost == 1 && rig.Chip.Firmware.PacketsTaken == 0, "a packet given all the same is lost, and does not reach the firmware");
        rig.CheckClean();
    }

    private static void ManyPackets()
    {
        Check.Case("More packets than the firmware takes at once");
        WifiRig rig = On(out List<byte[]> handed);
        BcmStation station = rig.Wifi.Station!;
        int sent = 0;
        int full = 0;
        bool served = true;
        for (int pass = 0; pass < 2000 && sent < 600; pass++)
        {
            while (sent < 600 && station.CanSend)
            {
                station.Send(Packet(rig, 100, (byte)sent));
                sent++;
            }

            full++;
            served &= Serve(rig, handed, 1) is null;
        }

        List<byte[]> others = rig.Chip.Firmware.Router.Others;
        bool ordered = others.Count == 600;
        for (int i = 0; i < others.Count && ordered; i++)
        {
            ordered = others[i].AsSpan().SequenceEqual(Packet(rig, 100, (byte)i));
        }

        Check.That(served && sent == 600 && full > 1, $"six hundred packets go out in {full} passes: the station waits for the firmware to take more");
        Check.That(ordered && station.PacketsLost == 0, "each arrives, in order");
        rig.CheckClean();

        Check.Case("A command that fails while a packet is sent");
        rig = On(out handed);
        station = rig.Wifi.Station!;
        rig.Controller.FailTransfer = 1;
        int resent = rig.Wifi.Frames!.Resent;
        Check.That(station.Send(Packet(rig, 60)) && station.PacketsSent == 1 && rig.Wifi.Frames.Resent == resent + 1, "the packet is written again, and goes");
        rig.Controller.FailArgument = PacketWrite;
        rig.Controller.FailArgumentTimes = 3;
        Check.That(!station.Send(Packet(rig, 60, 2)) && station.PacketsLost == 1 && station.PacketsSent == 1, "one that fails three times is lost, and counted so");
        Check.That(station.IsOn && station.Send(Packet(rig, 60, 3)) && station.PacketsSent == 2, "the network is not: the next packet goes");
        List<byte[]> arrived = rig.Chip.Firmware.Router.Others;
        Check.That(arrived.Count == 2 && arrived[0].AsSpan().SequenceEqual(Packet(rig, 60)) && arrived[1].AsSpan().SequenceEqual(Packet(rig, 60, 3)), "and the firmware saw the two that went, once each");
        rig.CheckClean();
    }

    private static void NewBroadcastKeys()
    {
        Check.Case("The access point changes the key of what it broadcasts");
        WifiRig rig = On(out List<byte[]> handed);
        BcmStation station = rig.Wifi.Station!;
        WifiFirmwareModel firmware = rig.Chip.Firmware;
        ModelAccessPoint accessPoint = firmware.AccessPoint;
        for (int i = 0; i < accessPoint.GroupKey.Length; i++)
        {
            accessPoint.GroupKey[i] ^= 0x5A;
        }

        accessPoint.GroupIndex = 2;
        accessPoint.GroupSequence = [0x11, 0x22, 0x33, 0x44, 0x55, 0x66, 0, 0];
        firmware.ChangeBroadcastKey();
        Check.Null(Serve(rig, handed), "the station is served");
        Check.That(accessPoint.GroupAnswers == 1 && station.Handshake!.GroupKeys == 1, "the message is answered, with a check the access point takes");
        Check.That(firmware.BroadcastKeysChanged == 1 && firmware.KeysAreRight && firmware.KeysGiven.Count == 3, "the chip has the new key, with its number and its count");
        Check.That(!station.Handshake!.HasNewGroupKey && !station.Handshake.HasNewKeys, "which is not new any more");
        Check.Equal(0, handed.Count, "the kernel is not handed the message");

        // Its answer lost: the access point sends the same key again.
        firmware.ChangeBroadcastKey();
        Check.Null(Serve(rig, handed), "the station is served");
        Check.That(accessPoint.GroupAnswers == 2 && firmware.KeysGiven.Count == 3, "the same key again is answered, and not given to the chip again: its count would go back");

        // The same bytes under another number are another key.
        accessPoint.GroupIndex = 1;
        firmware.ChangeBroadcastKey();
        Check.Null(Serve(rig, handed), "the station is served");
        Check.That(accessPoint.GroupAnswers == 3 && firmware.KeysGiven.Count == 4 && firmware.BroadcastKeysChanged == 2, "the same key under another number is given");
        Check.That(station.Send(Question(rig)) && Serve(rig, handed) is null && handed.Count == 1, "and packets still go both ways");
        rig.CheckClean();

        Check.Case("A firmware that refuses the new key");
        rig = On(out handed);
        rig.Chip.Firmware.RefusesBroadcastKey = true;
        rig.Chip.Firmware.AccessPoint.GroupKey[0] ^= 1;
        rig.Chip.Firmware.ChangeBroadcastKey();
        Check.Fails(Serve(rig, handed), "the broadcast key", "the network ends on it");
        Check.That(!rig.Wifi.Station!.IsOn && rig.Chip.Firmware.AccessPoint.GroupAnswers == 0, "and the access point is not told the key is in");
        rig.CheckClean();
    }

    private static void BroadcastKeysNotTaken()
    {
        Check.Case("Messages about the broadcast key that are not as they must be");
        WifiRig rig = On(out List<byte[]> handed);
        WifiFirmwareModel firmware = rig.Chip.Firmware;
        ModelAccessPoint accessPoint = firmware.AccessPoint;
        accessPoint.GroupKey[5] ^= 0x11;

        void PassedOver(byte[] message, string why, string what)
        {
            firmware.ChangeBroadcastKey(message);
            Check.Null(Serve(rig, handed), "the station is served");
            Check.That(rig.Wifi.Station!.Handshake!.LastPassedOver == why && accessPoint.GroupAnswers == 0 && firmware.KeysGiven.Count == 2, $"{what} is passed over: {rig.Wifi.Station.Handshake.LastPassedOver}");
        }

        accessPoint.SpoilsCheck = true;
        PassedOver(accessPoint.GroupMessage(), "a check that fails", "one whose check fails");
        accessPoint.SpoilsCheck = false;
        PassedOver(accessPoint.GroupMessage(information: 0x0382), "information 382", "one whose key is not wrapped");
        PassedOver(accessPoint.GroupMessage(information: 0x1182), "information 1182", "one that is not of a finished join");
        byte[] wrapped = accessPoint.GroupMessage(new byte[24]);
        PassedOver(wrapped, "no broadcast key of sixteen bytes", "one with no key in it");
        PassedOver(accessPoint.GroupMessage([0xDD, 14, 0x00, 0x0F, 0xAC, 0x01, 1, 0, 1, 2, 3, 4, 5, 6, 7, 8]), "no broadcast key of sixteen bytes", "one with a key of eight bytes");

        byte[] real = accessPoint.GroupMessage();
        firmware.ChangeBroadcastKey(real);
        Check.Null(Serve(rig, handed), "the station is served");
        Check.That(accessPoint.GroupAnswers == 1 && firmware.KeysGiven.Count == 3, "a right one after them is taken");
        firmware.ChangeBroadcastKey(real);
        Check.Null(Serve(rig, handed), "the station is served");
        Check.That(accessPoint.GroupAnswers == 1 && rig.Wifi.Station!.Handshake!.LastPassedOver == "an old count", "and the same message again is not, whoever sends it");
        rig.CheckClean();
        Check.Equal(NewKey, (ushort)((real[5] << 8) | real[6]), "what such a message says it is");
    }

    private static void BroadcastKeysTooEarly()
    {
        Check.Case("A new broadcast key before the join has its own");
        WpaHandshake exchange = CryptoChecks.Exchange();
        byte[] group = CryptoChecks.Carried().AsSpan(22).ToArray();
        byte[] nonce = WifiRig.Bytes(32, 7);
        byte[] early = CryptoChecks.FromAccessPoint(NewKey, 1, new byte[32], group);
        Check.That(exchange.Take(early) is null && exchange.Step == WpaStep.Waiting && exchange.LastPassedOver == "information 1382", "before any message of the join, it is passed over");
        Check.That(exchange.Take(CryptoChecks.FromAccessPoint(0x008A, 2, nonce, [])) is not null, "the first message is answered");
        Check.That(exchange.Take(CryptoChecks.FromAccessPoint(NewKey, 3, new byte[32], group)) is null && exchange.LastPassedOver == "information 1382", "before the keys of the join, it is passed over too");
        Check.That(!exchange.HasNewGroupKey && exchange.GroupKeys == 0 && exchange.GroupKey.Length == 0, "and no key is kept of it");
    }

    private static void Ends()
    {
        Check.Case("The access point lets the station go");
        WifiRig rig = On(out List<byte[]> handed);
        BcmStation station = rig.Wifi.Station!;
        rig.Chip.Firmware.LetGo();
        Check.Fails(Serve(rig, handed), "let the station go (reason 2)", "the network ends, and why is said");
        Check.That(!station.IsOn && !station.CanSend && station.JoinStep == WifiJoinStep.Left && rig.Wifi.JoinFailure is not null, "the station is on no more, for whoever looks");
        Check.Fails(rig.Wifi.Serve(_ => { }), "let the station go (reason 2)", "served again, it says the same");
        int taken = rig.Chip.Firmware.PacketsTaken;
        Check.That(!station.Send(Packet(rig, 60)) && rig.Chip.Firmware.PacketsTaken == taken, "and sends nothing");
        rig.CheckClean();

        Check.Case("A chip that says nothing for a while");
        rig = On(out handed);
        int failures = rig.Wifi.Frames!.RegisterFailures;
        rig.Controller.FailArgument = FirmwareChecks.SignalsRead;
        rig.Controller.FailArgumentTimes = int.MaxValue;
        string? ended = Serve(rig, handed, 100);
        Check.That(ended is null && rig.Wifi.Station!.IsOn && rig.Wifi.Frames.RegisterFailures == failures + 100, $"each asking that failed is counted, and the station waits for the next: {rig.Wifi.Frames.RegisterFailures - failures}");
        rig.Controller.FailArgument = null;
        Check.That(rig.Wifi.Station!.Send(Question(rig)) && Serve(rig, handed) is null && handed.Count == 1, "once the chip answers again, packets go both ways");
    }

    private static void PacketsThatWait()
    {
        Check.Case("The packets the kernel gave, while they wait");
        WifiOutgoing waiting = new();
        byte[] room = new byte[WifiOutgoing.LongestPacket];
        Check.Equal(0, waiting.Take(room), "none waits at first");
        Check.That(!waiting.TryAdd(new byte[13]) && !waiting.TryAdd(new byte[1515]) && waiting.Count == 0, "what is shorter than two addresses and a type, or longer than a packet, is not taken");
        Check.That(waiting.TryAdd(new byte[14]) && waiting.TryAdd(new byte[1514]) && waiting.Take(room) == 14 && waiting.Take(room) == 1514, "the shortest and the longest are");

        // Around the end of the room, several times over.
        byte next = 0;
        byte expected = 0;
        bool right = true;
        for (int round = 0; round < 50; round++)
        {
            while (waiting.TryAdd(Filled(next)))
            {
                next++;
            }

            right &= waiting.Count == WifiOutgoing.MostWaiting;
            for (int i = 0; i < 7 + (round % 5); i++)
            {
                int length = waiting.Take(room);
                byte[] one = Filled(expected++);
                right &= length == one.Length && room.AsSpan(0, length).SequenceEqual(one);
            }
        }

        Check.That(right, "thirty-two wait at most, and leave in the order they came, whole");
        waiting.Clear();
        Check.That(waiting.Count == 0 && waiting.Take(room) == 0 && waiting.TryAdd(Filled(9)) && waiting.Take(room) == Filled(9).Length && room[14] == Filled(9)[14], "forgotten, none waits, and the next is taken");
    }

    private static byte[] Filled(byte seed)
    {
        byte[] packet = new byte[14 + (seed * 5)];
        Array.Fill(packet, (byte)(seed ^ 0x3C));
        return packet;
    }
}
