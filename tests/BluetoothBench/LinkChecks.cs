using System;
using System.Linq;
using System.Security.Cryptography;
using GlieseOS.Drivers.Bluetooth;
using GlieseOS.Drivers.Bluetooth.Link;
using GlieseOS.Drivers.Crypto;

namespace GlieseOS.Tests;

/// <summary>The watch's side of a link with a controller and a phone that say what they should not, or nothing.</summary>
internal static class LinkChecks
{
    private const uint Period = 10000;

    public static void Run()
    {
        Starts();
        Pieces();
        PairingRefusals();
        Limits();
        Keys();
        Chips();
        Anything();
    }

    private static void Starts()
    {
        Check.Case("The watch goes on the air, with a chip that has less");
        (FakeController chip, PhoneLink link, FakeDelay _) = Make();
        Check.Null(link.Start(), "it is on the air");
        Check.That(chip.Last(0x200A) is [1], "the chip was told so last");
        Check.That(chip.Last(0x2005)!.SequenceEqual(link.Address.Bytes) && (link.Address.Bytes[5] & 0xC0) == 0xC0, "after the watch's own address");
        Check.Equal("C2:1A:2B:3C:4D:5E", link.Address.ToString(), "which is made of the chip's");

        (chip, link, _) = Make();
        chip.Statuses[0x0C6D] = 0x01;
        Check.Null(link.Start(), "a chip that has low energy alone does as well");
        foreach (ushort number in new ushort[] { 0x0C01, 0x2001, 0x2002, 0x2005, 0x2006, 0x2008, 0x2009, 0x200A })
        {
            (chip, link, _) = Make();
            chip.Statuses[number] = 0x0C;
            Check.Fails(link.Start(), $"{number:X4} refused (0C)", "a refusal is said");
        }

        (chip, link, _) = Make();
        chip.Unanswered.Add(0x0C6D);
        Check.Fails(link.Start(), "0C6D not answered", "so is a silence");
        (chip, link, _) = Make();
        chip.Room = 0;
        Check.Fails(link.Start(), "room for 0 pieces of 0", "so is a chip with no room");
        (chip, link, _) = Make(0, 0);
        chip.Shared = (1021, 8);
        Check.Null(link.Start(), "one that shares its room with the older Bluetooth is taken");
    }

    private static void Pieces()
    {
        Check.Case("Packets in pieces, and pieces that are none");
        (FakeController chip, PhoneLink link, FakeDelay delay) = Connected();
        byte[] read = [0x0A, 0x03, 0x00];
        byte[] name = [0x0B, .. "Espruino Gliese"u8];
        for (int length = 1; length <= 8; length++)
        {
            chip.Sent.Clear();
            chip.Send(LinkPackets.Attributes, read, length);
            Step(link, delay);
            Check.That((length < 4) == (chip.Sent.Count == 0), $"pieces of {length}: {(length < 4 ? "too short to start a packet" : "answered")}");
        }

        int dropped = link.Packets!.Dropped;
        chip.Sent.Clear();
        chip.SendPiece(true, [1, 2, 3, 4, 5]);
        chip.SendPiece(false, [3, 0, 4, 0, 0x0A]);
        chip.SendPiece(false, [3, 0, 4, 0, 0x0A, 0x05, 0x00]);
        chip.SendPiece(false, [3, 0, 4, 0, 0x0A]);
        chip.SendPiece(true, [0x03, 0x00, 0x00]);
        chip.SendPiece(false, [0xFF, 0xFF, 4, 0, 0x0A, 0x03, 0x00]);
        chip.SendPiece(true, [0x0A, 0x03, 0x00]);
        chip.SendPiece(false, []);
        chip.SendPiece(false, [3, 0, 4, 0, .. read], 0x0041);
        Step(link, delay);
        Check.That(chip.Sent.Count == 1 && chip.Sent[0].Payload.Length == 3, "a packet cut short, one too long, one of another link: only the whole one is answered");
        Check.Equal(4, link.Packets.Dropped - dropped, "the others are counted");

        chip.Sent.Clear();
        chip.Send(0x0007, read);
        chip.Send(LinkPackets.Attributes, []);
        chip.Send(LinkPackets.Pairing, []);
        chip.Send(LinkPackets.Signals, [0x12, 0x07, 0x00]);
        Step(link, delay);
        Check.Equal(0, chip.Sent.Count, "an unknown channel and empty packets are not");
        chip.Send(LinkPackets.Signals, [0x12, 0x07, 0x08, 0x00, 0, 0, 0, 0, 0, 0, 0, 0]);
        chip.Send(LinkPackets.Signals, [0x13, 0x08, 0x02, 0x00, 0, 0]);
        Step(link, delay);
        Check.That(chip.Sent.Count == 1 && chip.LastOn(LinkPackets.Signals) is [0x01, 0x07, 0x02, 0x00, 0x00, 0x00], "a request about the link is told no, an answer to none is not");

        Check.Case("A chip with little room, that takes its time");
        (chip, link, delay) = Connected(27, 1);
        chip.SaysLeft = false;
        chip.Send(LinkPackets.Attributes, [0x02, 0xF7, 0x00]);
        chip.Send(LinkPackets.Attributes, [0x04, 0x01, 0x00, 0x0C, 0x00]);
        chip.Send(LinkPackets.Attributes, read);
        for (int i = 0; i < 20; i++)
        {
            Step(link, delay);
            chip.Left();
        }

        Check.That(chip.Sent.Count == 3 && chip.Sent[2].Payload.SequenceEqual(name), "every answer leaves, in its order");
        Check.Equal(27, chip.LongestPiece, "in pieces it can take");
        Check.Equal(0, chip.PastTheRoom, "and never one past its room");
    }

    private static void PairingRefusals()
    {
        Check.Case("Pairings that are not taken");
        byte[] good = [0x01, 0x04, 0x00, 0x0D, 0x10, 0x0F, 0x0F];
        (string What, byte[] Request, byte Why)[] requests =
        [
            ("the older pairing", [0x01, 0x04, 0x00, 0x05, 0x10, 0x0F, 0x0F], 0x03),
            ("a phone that shows and does not type", [0x01, 0x00, 0x00, 0x0D, 0x10, 0x0F, 0x0F], 0x03),
            ("one that says yes or no", [0x01, 0x01, 0x00, 0x0D, 0x10, 0x0F, 0x0F], 0x03),
            ("one that does neither", [0x01, 0x03, 0x00, 0x0D, 0x10, 0x0F, 0x0F], 0x03),
            ("one nobody knows", [0x01, 0x09, 0x00, 0x0D, 0x10, 0x0F, 0x0F], 0x03),
            ("one that has read a tag", [0x01, 0x04, 0x01, 0x0D, 0x10, 0x0F, 0x0F], 0x02),
            ("a key of 15 bytes", [0x01, 0x04, 0x00, 0x0D, 0x0F, 0x0F, 0x0F], 0x06),
            ("a request cut short", [0x01, 0x04, 0x00, 0x0D, 0x10, 0x0F], 0x0A),
            ("a message nobody knows", [0x0F], 0x07),
            ("a promise with no pairing", [0x03, .. new byte[16]], 0x08),
            ("a proof with no pairing", [0x0D, .. new byte[16]], 0x08),
        ];
        foreach ((string what, byte[] request, byte why) in requests)
        {
            (FakeController chip, PhoneLink link, FakeDelay delay) = Connected();
            chip.Send(LinkPackets.Pairing, request);
            Step(link, delay);
            Check.That(chip.LastOn(LinkPackets.Pairing) is [0x05, byte said] && said == why && link.Code is null && !link.Pairing.IsUnderWay, $"{what}: {why:X2}");
        }

        (string What, Func<PhoneLink, FakeController, byte[]> Point, byte Why)[] points =
        [
            ("a point beside the curve", static (_, _) => [0x0C, .. Point(5).AsSpan(1, 63), 0x01], 0x0B),
            ("the point (0, 0)", static (_, _) => [0x0C, .. new byte[64]], 0x0B),
            ("a point cut short", static (_, _) => Point(5)[..64], 0x0A),
            ("a promise in its place", static (_, _) => [0x03, .. new byte[16]], 0x08),
        ];
        foreach ((string what, Func<PhoneLink, FakeController, byte[]> point, byte why) in points)
        {
            (FakeController chip, PhoneLink link, FakeDelay delay) = Connected();
            chip.Send(LinkPackets.Pairing, good);
            Step(link, delay);
            Check.That(chip.LastOn(LinkPackets.Pairing) is [0x02, 0x00, 0x00, 0x0D, 0x10, 0x00, 0x00], $"{what}: the pairing starts");
            chip.Send(LinkPackets.Pairing, point(link, chip));
            Step(link, delay);
            Check.That(chip.LastOn(LinkPackets.Pairing) is [0x05, byte said] && said == why && link.Code is null, $"and ends there, with no code: {why:X2}");
        }

        (FakeController controller, PhoneLink watch, FakeDelay time) = Connected();
        controller.Send(LinkPackets.Pairing, good);
        controller.Send(LinkPackets.Pairing, Point(5));
        Step(watch, time);
        string? first = watch.Code;
        byte[] own = controller.LastOn(LinkPackets.Pairing)!;
        controller.Send(LinkPackets.Pairing, good);
        controller.Send(LinkPackets.Pairing, Point(5));
        Step(watch, time);
        Check.That(first is not null && watch.Code is not null && watch.Code != first, "a phone that starts over gets another code");
        Check.That(!controller.LastOn(LinkPackets.Pairing)!.SequenceEqual(own), "and another point");
        controller.Disconnect();
        Step(watch, time);
        Check.Null(watch.Code, "a phone that leaves takes its code away");
    }

    private static void Limits()
    {
        Check.Case("Phones that let time go by");
        (FakeController chip, PhoneLink link, FakeDelay delay) = Connected();
        int steps = 0;
        for (; steps < 4000 && chip.Last(0x0406) is null; steps++)
        {
            Step(link, delay);
        }

        Check.That(steps is > 2900 and < 3100 && chip.Last(0x0406) is [0x40, 0x00, 0x13], $"one that does nothing is told to leave after {steps / 100} s");
        int asked = chip.Commands.Count;
        for (int i = 0; i < 100; i++)
        {
            Step(link, delay);
        }

        Check.Equal(asked, chip.Commands.Count, "once");
        chip.Disconnect();
        Step(link, delay);
        Check.That(!link.IsConnected && chip.Last(0x200A) is [1] && chip.Commands[^1].Number == 0x200A, "and the watch can be found again");

        (chip, link, delay) = Connected();
        chip.Send(LinkPackets.Pairing, [0x01, 0x04, 0x00, 0x0D, 0x10, 0x0F, 0x0F]);
        chip.Send(LinkPackets.Pairing, Point(5));
        Step(link, delay);
        Check.That(link.Code is not null, "one that was shown a code");
        for (steps = 0; steps < 4000 && link.Code is not null; steps++)
        {
            Step(link, delay);
        }

        Check.That(steps is > 2900 and < 3100, $"has {steps / 100} s to type it");
        Step(link, delay);
        Check.That(chip.Last(0x0406) is not null, "and leaves");

        // Each of these three fails. The fourth is not even looked at, for a minute.
        (chip, link, delay) = Connected();
        for (int i = 0; i < 3; i++)
        {
            chip.Send(LinkPackets.Pairing, [0x01, 0x04, 0x00, 0x05, 0x10, 0x0F, 0x0F]);
            Step(link, delay);
        }

        byte[] good = [0x01, 0x04, 0x00, 0x0D, 0x10, 0x0F, 0x0F];
        chip.Send(LinkPackets.Pairing, good);
        Step(link, delay);
        Check.That(chip.LastOn(LinkPackets.Pairing) is [0x05, 0x09], "after three failures no pairing is taken");
        delay.Wait(61000000);
        chip.Disconnect();
        chip.Connect();
        chip.Send(LinkPackets.Pairing, good);
        Step(link, delay);
        Check.That(chip.LastOn(LinkPackets.Pairing) is [0x02, ..], "for a minute");
    }

    private static void Keys()
    {
        Check.Case("Keys that are asked for");
        (FakeController chip, PhoneLink link, FakeDelay delay) = Connected();
        chip.SayEvent(0x3E, 0x05, 0x40, 0x00, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
        Step(link, delay);
        Check.That(chip.Last(0x201B) is [0x40, 0x00] && chip.Last(0x201A) is null, "the watch has none for a phone it does not know");
        Check.Equal(1, link.KeysMissing, "and counts it");
        chip.SayEvent(0x08, 0x06, 0x40, 0x00, 0x00);
        Step(link, delay);
        Check.That(!link.IsTrusted, "an encryption that failed opens nothing");
        chip.SayEvent(0x08, 0x00, 0x41, 0x00, 0x01);
        Step(link, delay);
        Check.That(!link.IsTrusted, "nor does another link's");
        Check.That(!link.Tell("nobody"u8), "and nothing is told to a phone that is not to be trusted");
    }

    private static void Chips()
    {
        Check.Case("A chip that goes wrong");
        (FakeController chip, PhoneLink link, FakeDelay delay) = Connected();
        chip.SayEvent(0x10, 0x42);
        delay.Wait(Period);
        Check.Fails(link.Step(), "the chip broke (42)", "it says so itself");
        Check.That(!link.IsConnected && !link.IsTrusted && link.Failure is not null, "and there is no link any more");
        int commands = chip.Commands.Count;
        link.Step();
        Check.Equal(commands, chip.Commands.Count, "nothing more is asked of it");

        (chip, link, delay) = Connected();
        chip.Unanswered.Add(0x200A);
        chip.Disconnect();
        delay.Wait(Period);
        Check.Fails(link.Step(), "200A not answered", "it stops answering");

        (chip, link, delay) = Connected();
        chip.Statuses[0x200A] = 0x0C;
        chip.Disconnect();
        delay.Wait(Period);
        Check.Null(link.Step(), "one that refuses a command is still there");
    }

    /// <summary>Packets drawn at random, most of them nearly right: the watch goes on, trusts nobody and takes nothing.</summary>
    private static void Anything()
    {
        Check.Case("A hundred thousand packets drawn at random");
        (FakeController chip, PhoneLink link, FakeDelay delay) = Connected();
        Random random = new(43);
        int lines = 0;
        link.Service.LineCame = _ => lines++;
        byte[] firsts = [0x01, 0x03, 0x04, 0x05, 0x0C, 0x0D];
        string? failure = null;
        for (int i = 0; i < 100000 && failure is null; i++)
        {
            byte[] bytes = new byte[random.Next(0, 70)];
            random.NextBytes(bytes);
            switch (random.Next(5))
            {
                case 0:
                    chip.Send((ushort)random.Next(3, 8), bytes, random.Next(1, 60));
                    break;
                case 1:
                    byte[] message = [firsts[random.Next(firsts.Length)], .. bytes];
                    chip.Send(LinkPackets.Pairing, random.Next(3) == 0 ? [0x01, 0x04, 0x00, 0x0D, 0x10, 0x0F, 0x0F] : message);
                    break;
                case 2:
                    chip.SendPiece(random.Next(2) == 0, bytes);
                    break;
                case 3:
                    // An event the chip can say, cut or wrong. Not that it broke, nor that a link is encrypted: those are its word.
                    byte[] events = [0x05, 0x13, 0x30, 0x3E, 0x0E, 0x0F, 0xFF];
                    byte number = events[random.Next(events.Length)];
                    if (number != 0x30 || bytes.Length == 0 || bytes[0] != 0)
                    {
                        chip.SayEvent(number, bytes.AsSpan(0, Math.Min(bytes.Length, 30)));
                    }

                    break;
                default:
                    if (!link.IsConnected)
                    {
                        chip.Connect();
                    }
                    else if (random.Next(40) == 0)
                    {
                        chip.Disconnect();
                    }

                    break;
            }

            delay.Wait(Period);
            failure = link.Step();
        }

        Check.Null(failure, "the watch is still on the air");
        Check.That(!link.IsTrusted && !link.HasPhone && link.Pairing.Successes == 0, "it trusts nobody");
        Check.That(lines == 0 && link.Service.Bytes == 0, "and nothing was written to it");
        Check.That(link.Links > 100 && link.Pairing.Failures > 100, $"after {link.Links} links and {link.Pairing.Failures} pairings that failed");
    }

    private static (FakeController Chip, PhoneLink Link, FakeDelay Delay) Make(ushort pieceLength = 27, byte room = 4)
    {
        FakeController chip = new() { PieceLength = pieceLength, Room = room };
        FakeDelay delay = new();
        PhoneLink link = new(new HciPort(chip, delay), SessionChecks.ChipAddress, "Espruino Gliese", RandomNumberGenerator.Fill, new ListLog(), () => delay.Total);
        return (chip, link, delay);
    }

    /// <summary>A watch on the air, with a phone on its link.</summary>
    private static (FakeController Chip, PhoneLink Link, FakeDelay Delay) Connected(ushort pieceLength = 27, byte room = 4)
    {
        (FakeController chip, PhoneLink link, FakeDelay delay) = Make(pieceLength, room);
        string? failure = link.Start();
        chip.Connect();
        Step(link, delay);
        if (failure is not null || !link.IsConnected)
        {
            Check.Null(failure ?? "no link", "a phone is on the link");
        }

        return (chip, link, delay);
    }

    private static void Step(PhoneLink link, FakeDelay delay)
    {
        delay.Wait(Period);
        string? failure = link.Step();
        if (failure is not null)
        {
            Check.Null(failure, "the watch goes on");
        }
    }

    /// <summary>The message that tells a phone's point, of a number.</summary>
    private static byte[] Point(byte number)
    {
        byte[] secret = new byte[P256.Length];
        secret[^1] = number;
        byte[] x = new byte[P256.Length];
        byte[] y = new byte[P256.Length];
        P256.TryMakePoint(secret, x, y);
        Array.Reverse(x);
        Array.Reverse(y);
        return [0x0C, .. x, .. y];
    }
}
