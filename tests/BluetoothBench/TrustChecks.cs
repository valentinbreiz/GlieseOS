using System;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using GlieseOS.Drivers.Bench.Models;
using GlieseOS.Drivers.Bluetooth;
using GlieseOS.Drivers.Bluetooth.Link;

namespace GlieseOS.Tests;

/// <summary>Who the watch trusts, and for how long: pairings that go to their end, or nearly.</summary>
internal static class TrustChecks
{
    private const string Line = "hello\n";

    public static void Run()
    {
        Phones();
        Codes();
        Rooms();
        OverTheLine();
    }

    private static void Phones()
    {
        Check.Case("A phone that is trusted, and those that come after it");
        (FakeController chip, PhoneLink link, Action step) = Connected();
        FakePhone phone = new(chip, link.Address, step);
        Check.Equal(0, phone.Finish(phone.Start(), uint.Parse(link.Code!, CultureInfo.InvariantCulture)), "it types the code, and is paired");
        Write(chip, step);
        Check.Equal(0, link.Service.Lines, "it writes nothing before the encryption");
        Check.That(phone.Encrypt() && link.IsTrusted, "then the link is encrypted, with the key of both");
        Write(chip, step);
        Check.Equal(1, link.Service.Lines, "and it writes");
        Check.That(Listen(chip, step) is [0x13], "it asks to be told");
        Check.That(link.Tell("back"u8) && Said(chip, step) is [0x1B, 0x0B, 0x00, (byte)'b', .., (byte)'k'], "and is");

        Again(chip, step);
        Write(chip, step);
        Check.That(!link.IsTrusted && link.Service.Lines == 1, "another phone right after is not trusted");
        Check.That(!link.Tell("back"u8) && Listen(chip, step) is [0x01, 0x12, 0x0C, 0x00, 0x05], "nor told anything");
        Check.That(!phone.Encrypt(1) && chip.Commands[^1].Number == 0x201B, "a key asked for with a number is not the watch's");
        Check.That(phone.Encrypt() && link.IsTrusted, "the first one comes back with its key alone");
        Check.That(!link.Tell("back"u8), "and is told nothing before it asks again");
        chip.SayEvent(0x08, 0x00, (byte)FakeController.Handle, 0, 0x00);
        step();
        Check.That(!link.IsTrusted, "a link that is not encrypted any more is not trusted");

        Again(chip, step);
        FakePhone second = new(chip, link.Address, step);
        Check.Equal(0, second.Finish(second.Start(), uint.Parse(link.Code!, CultureInfo.InvariantCulture)), "a second phone is paired");
        Again(chip, step);
        Check.That(phone.Encrypt() && link.IsTrusted, "and leaves before the encryption: the first is still the one that is known");
        Again(chip, step);
        second.Finish(second.Start(), uint.Parse(link.Code!, CultureInfo.InvariantCulture));
        Check.That(second.Encrypt(), "it comes back, and stays");
        Again(chip, step);
        Check.That(!phone.Encrypt() && second.Encrypt(), "the first is not known any more");
    }

    private static void Codes()
    {
        Check.Case("Codes that are not the one");
        foreach (int bit in new[] { 0, 7, 19 })
        {
            (FakeController chip, PhoneLink link, Action step) = Connected();
            FakePhone phone = new(chip, link.Address, step);
            var started = phone.Start();
            byte why = phone.Finish(started, uint.Parse(link.Code!, CultureInfo.InvariantCulture) ^ (1u << bit));
            Check.That(why == 0x04 && phone.Bits == bit && link.Code is null, $"one bit of it wrong: found out at that bit, the {bit + 1}th");
            Check.That(!phone.Encrypt() && !link.IsTrusted, "and there is no key");
        }

        (FakeController bent, PhoneLink watch, Action look) = Connected();
        FakePhone other = new(bent, watch.Address, look);
        var begun = other.Start();
        Check.Equal(0x0B, other.Finish(begun, uint.Parse(watch.Code!, CultureInfo.InvariantCulture), bendsProof: true), "the right code with a wrong proof");
        Check.That(watch.Pairing.Successes == 0 && !watch.HasPhone, "is no pairing");

        (bent, watch, look) = Connected();
        other = new FakePhone(bent, watch.Address, look);
        other.Start();
        Check.That(watch.Code is not null, "a code is shown");
        watch.Decline();
        look();
        Check.That(watch.Code is null && bent.LastOn(LinkPackets.Pairing) is [0x05, 0x01], "who wears the watch says no: the phone is told");
    }

    private static void Rooms()
    {
        Check.Case("What a phone leaves behind");
        (FakeController chip, PhoneLink link, Action step) = Connected(room: 1);
        chip.SaysLeft = false;
        byte[] read = [0x0A, 0x03, 0x00];
        chip.Send(LinkPackets.Attributes, read);
        step();
        Again(chip, step);
        chip.Sent.Clear();
        chip.Send(LinkPackets.Attributes, read);
        step();
        Check.Equal(1, chip.Sent.Count, "the chip's room is free again once it is gone");

        (chip, link, step) = Connected();
        chip.SendPiece(false, [0x00, 0x01, 0x04, 0x00, .. new byte[23]]);
        for (int i = 0; i < 8; i++)
        {
            chip.SendPiece(true, new byte[27]);
        }

        chip.SendPiece(true, new byte[17]);
        chip.Send(LinkPackets.Attributes, read);
        step();
        Check.That(link.Packets!.Dropped == 1 && chip.Sent.Count == 1, "a packet a little too long is dropped whole");

        chip.Say([0x02, 0x40, 0x20, 0xD0, 0x07, .. new byte[2000]]);
        chip.Send(LinkPackets.Attributes, read);
        step();
        Check.That(chip.Sent.Count == 2 && link.Port.Noise == 2005, "and one no chip can say is noise");
    }

    /// <summary>The whole of it as the kernel has it: the chip with its firmware at the end of its serial line, then the phone that was written down.</summary>
    private static void OverTheLine()
    {
        Check.Case("The link that took place, over the serial line and its chip");
        LinkSession session = new(File.ReadAllText("session.txt"));
        BluetoothRig rig = new();
        rig.Peer.Session = session;
        Check.Null(rig.Line.Start(), "the line starts");
        Check.Null(rig.Chip.Start() ?? rig.Chip.Load(BluetoothRig.MadeUpFirmware(out _)), "the chip runs its firmware");
        PhoneLink link = new(rig.Chip.Port, rig.Chip.Address, "Espruino Gliese", static bytes => bytes.Clear(), rig.Log, () => rig.Delay.Total);
        Check.Null(link.Start(), "the watch is on the air");
        string? failure = null;
        int looks = 0;
        for (; looks < 3000 && failure is null && !session.IsOver && session.DiffersAt < 0; looks++)
        {
            failure = link.Step();
            rig.Delay.Wait(10000);
        }

        Check.Null(failure, "and stays there");
        Check.That(session.IsOver && session.DiffersAt < 0 && link.IsTrusted, $"every byte is the one of then ({session.Same})");
        Check.Equal(4, link.Service.Lines, "the lines came");

        // The code took 3.9 s to type. A packet longer than the engine's FIFO is taken in one look.
        Check.That(looks < 430, $"in {looks} looks");
        Check.Equal(0, rig.Uart.Overruns + rig.Line.Engine.Lost + rig.Line.Engine.BadFrames + link.Port.Noise, "nothing was lost on the line, which is read every 10 ms");
        rig.CheckClean();
    }

    /// <summary>The phone leaves, and one comes.</summary>
    private static void Again(FakeController chip, Action step)
    {
        chip.Disconnect();
        chip.Connect();
        step();
    }

    private static void Write(FakeController chip, Action step)
    {
        chip.Send(LinkPackets.Attributes, [0x52, 0x09, 0x00, .. System.Text.Encoding.ASCII.GetBytes(Line)]);
        step();
    }

    private static byte[]? Listen(FakeController chip, Action step)
    {
        chip.Send(LinkPackets.Attributes, [0x12, 0x0C, 0x00, 0x01, 0x00]);
        return Said(chip, step);
    }

    private static byte[]? Said(FakeController chip, Action step)
    {
        step();
        return chip.LastOn(LinkPackets.Attributes);
    }

    private static (FakeController Chip, PhoneLink Link, Action Step) Connected(byte room = 4)
    {
        FakeController chip = new() { Room = room };
        FakeDelay delay = new();
        PhoneLink link = new(new HciPort(chip, delay), SessionChecks.ChipAddress, "Espruino Gliese", RandomNumberGenerator.Fill, new ListLog(), () => delay.Total);
        Action step = () =>
        {
            delay.Wait(10000);
            if (link.Step() is string failure)
            {
                Check.Null(failure, "the watch goes on");
            }
        };
        Check.Null(link.Start(), "the watch is on the air");
        chip.Connect();
        step();
        return (chip, link, step);
    }
}
