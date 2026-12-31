using System;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using GlieseOS.Drivers.Bluetooth;
using GlieseOS.Drivers.Bluetooth.Link;

namespace GlieseOS.Tests;

/// <summary>What who wears the watch asks in Settings: Bluetooth off and on, and the phone forgotten.</summary>
internal static class SwitchChecks
{
    private const ushort Disconnect = 0x0406;
    private const ushort SetVisible = 0x200A;
    private const string Line = "hello\n";

    public static void Run()
    {
        Alone();
        WithAPhone();
        AsAPhoneComes();
        Forgotten();
        ForgottenWhilePairing();
        Chips();
    }

    private static void Alone()
    {
        Check.Case("Bluetooth turned off and on, with no phone");
        (FakeController chip, PhoneLink link, Action step) = Make();
        Check.Equal(PhoneLinkState.Waiting, link.State, "the watch starts on, and waits for a phone");
        int before = chip.Commands.Count;
        step();
        Check.Equal(before, chip.Commands.Count, "nothing is asked of the chip meanwhile");

        link.Turn(false);
        Check.Equal(PhoneLinkState.Off, link.State, "off is said at once");
        Check.Equal(before, chip.Commands.Count, "the chip is spoken to by its own thread alone");
        step();
        Check.That(chip.Last(SetVisible) is [0], "which has the watch leave the air");
        int asked = chip.Commands.Count;
        step();
        step();
        Check.Equal(asked, chip.Commands.Count, "once");

        link.Turn(true);
        step();
        Check.That(chip.Last(SetVisible) is [1] && link.State == PhoneLinkState.Waiting && chip.Commands.Count == asked + 1, "on again, it can be found");
        link.Turn(false);
        link.Turn(true);
        step();
        Check.Equal(asked + 1, chip.Commands.Count, "off and on between two looks is nothing");
    }

    private static void WithAPhone()
    {
        Check.Case("Bluetooth turned off with the phone there");
        (FakeController chip, PhoneLink link, Action step) = Make();
        FakePhone phone = Paired(chip, link, step);
        Check.Equal(PhoneLinkState.Connected, link.State, "the phone is there");
        link.Turn(false);
        step();
        Check.That(chip.Last(Disconnect) is [0x40, 0x00, 0x13] && chip.Last(SetVisible) is not [0], "it is let go");
        int lines = link.Service.Lines;
        Write(chip, step);
        Check.That(link.Service.Lines == lines && !link.IsTrusted && !link.Tell("back"u8), "what it still says is not heard, and it is told nothing");
        int sent = chip.Sent.Count;
        chip.Send(LinkPackets.Attributes, [0x12, 0x0C, 0x00, 0x01, 0x00]);
        step();
        Check.Equal(sent, chip.Sent.Count, "not even that it is not trusted, which would have it ask for a pairing");
        int ends = chip.Commands.Count(command => command.Number == Disconnect);
        step();
        Check.Equal(ends, chip.Commands.Count(command => command.Number == Disconnect), "it is told once");

        chip.Disconnect();
        int asked = chip.Commands.Count;
        step();
        step();
        Check.That(!link.IsConnected && link.State == PhoneLinkState.Off && chip.Commands.Count == asked, "gone, the watch stays off the air: a chip that took a phone does not call any more");
        Check.That(link.HasPhone, "the phone is still known");

        link.Turn(true);
        step();
        Check.That(chip.Last(SetVisible) is [1], "on again, the watch can be found");
        chip.Connect();
        step();
        Check.Equal(PhoneLinkState.Joining, link.State, "a phone comes");
        Check.That(phone.Encrypt() && link.State == PhoneLinkState.Connected && link.Code is null, "the same: it needs no code");
        Write(chip, step);
        Check.Equal(lines + 1, link.Service.Lines, "and is heard");
    }

    private static void AsAPhoneComes()
    {
        Check.Case("Bluetooth turned off as a phone comes");
        (FakeController chip, PhoneLink link, Action step) = Make();
        link.Turn(false);
        chip.Connect();
        step();
        Check.That(chip.Last(Disconnect) is not null && link.State == PhoneLinkState.Off, "it is let go");
        chip.Send(LinkPackets.Pairing, [0x01, 0x04, 0x00, 0x0D, 0x10, 0x00, 0x00]);
        step();
        Check.That(chip.LastOn(LinkPackets.Pairing) is null && link.Code is null, "and is not paired meanwhile");

        // The chip takes the order to call, and a phone comes before it says so.
        (chip, link, step) = Make();
        link.Turn(false);
        step();
        link.Turn(true);
        chip.ComesBeforeAnswer = SetVisible;
        step();
        step();
        Check.That(link.IsConnected && link.State == PhoneLinkState.Joining, "a phone that comes before the chip answered is not missed");

        // The chip said a phone came, and that it did not after all.
        (chip, link, step) = Make();
        chip.SayEvent(0x3E, 0x01, 0x3C, (byte)FakeController.Handle, 0, 1, 1, 0xF0, 0xF1, 0xF2, 0xF3, 0xF4, 0xC5, 0x18, 0, 0, 0, 0x2A, 0, 0);
        int asked = chip.Commands.Count;
        step();
        Check.That(chip.Commands.Count == asked + 1 && chip.Last(SetVisible) is [1], "a phone that did not come after all: the watch calls again");
    }

    private static void Forgotten()
    {
        Check.Case("The phone is forgotten");
        (FakeController chip, PhoneLink link, Action step) = Make();
        FakePhone phone = Paired(chip, link, step);
        link.Forget();
        Check.That(!link.HasPhone && link.State == PhoneLinkState.Waiting, "it is said at once");
        step();
        Check.That(chip.Last(Disconnect) is not null && !link.IsTrusted, "it is let go");

        // The chip was given the key before, and says so late.
        chip.SayEvent(0x08, 0x00, (byte)FakeController.Handle, 0, 0x01);
        Write(chip, step);
        Check.That(!link.IsTrusted && link.Service.Lines == 0, "an encryption said late does not bring it back");
        chip.Disconnect();
        step();
        Check.That(chip.Last(SetVisible) is [1] && link.IsOn, "the watch can be found again");
        chip.Connect();
        step();
        int missing = link.KeysMissing;
        Check.That(!phone.Encrypt() && chip.Commands[^1].Number == 0x201B && link.KeysMissing == missing + 1, "the phone's key is not known any more");
        Check.Equal(0, phone.Finish(phone.Start(), Code(link)), "a new code has it paired again");
        Check.That(phone.Encrypt() && link.State == PhoneLinkState.Connected && link.HasPhone, "and there");

        chip.Disconnect();
        step();
        link.Forget();
        int asked = chip.Commands.Count;
        step();
        Check.That(!link.HasPhone && chip.Commands.Count == asked, "with the phone away there is nothing to tell the chip");
        chip.Connect();
        step();
        Check.That(!phone.Encrypt(), "and it is not known either");
    }

    private static void ForgottenWhilePairing()
    {
        Check.Case("A phone is forgotten between its code and its encryption");
        (FakeController chip, PhoneLink link, Action step) = Make();
        chip.Connect();
        step();
        FakePhone phone = new(chip, link.Address, step);
        Check.Equal(0, phone.Finish(phone.Start(), Code(link)), "it typed the code");
        link.Forget();
        step();
        Check.That(!phone.Encrypt() && !link.IsTrusted && !link.HasPhone, "its key is not known");
    }

    private static void Chips()
    {
        Check.Case("Bluetooth turned off, with a chip that goes wrong");
        (FakeController chip, PhoneLink link, Action step) = Make();
        chip.Statuses[SetVisible] = 0x0C;
        link.Turn(false);
        int asked = chip.Commands.Count;
        step();
        step();
        Check.That(link.Failure is null && chip.Commands.Count == asked + 1, "one that refuses is asked once, and is still there");

        (chip, link, step) = Make();
        chip.Unanswered.Add(SetVisible);
        link.Turn(false);
        link.Step();
        Check.Fails(link.Failure, "200A not answered", "one that does not answer is a failure");
        Check.Equal(PhoneLinkState.Failed, link.State, "which is said before that it is off");
        link.Turn(true);
        link.Forget();
        asked = chip.Commands.Count;
        link.Step();
        Check.Equal(asked, chip.Commands.Count, "and nothing more is asked of it");
    }

    private static uint Code(PhoneLink link)
    {
        return uint.Parse(link.Code!, CultureInfo.InvariantCulture);
    }

    private static FakePhone Paired(FakeController chip, PhoneLink link, Action step)
    {
        chip.Connect();
        step();
        FakePhone phone = new(chip, link.Address, step);
        Check.That(phone.Finish(phone.Start(), Code(link)) == 0 && phone.Encrypt(), "a phone is paired");
        return phone;
    }

    private static void Write(FakeController chip, Action step)
    {
        chip.Send(LinkPackets.Attributes, [0x52, 0x09, 0x00, .. System.Text.Encoding.ASCII.GetBytes(Line)]);
        step();
    }

    private static (FakeController Chip, PhoneLink Link, Action Step) Make()
    {
        FakeController chip = new();
        FakeDelay delay = new();
        PhoneLink link = new(new HciPort(chip, delay), SessionChecks.ChipAddress, "Espruino Gliese", RandomNumberGenerator.Fill, new ListLog(), () => delay.Total);
        Check.Null(link.Start(), "the watch is on the air");
        Action step = () =>
        {
            delay.Wait(10000);
            if (link.Step() is string failure)
            {
                Check.Null(failure, "the watch goes on");
            }
        };
        return (chip, link, step);
    }
}
