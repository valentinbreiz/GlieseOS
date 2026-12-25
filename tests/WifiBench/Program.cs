using System;
using GlieseOS.Drivers.Bench;
using GlieseOS.Drivers.Qualcomm;
using GlieseOS.Drivers.Sdio;

namespace GlieseOS.Tests;

/// <summary>
/// The WiFi chip's drivers against a model of the watch's hardware, as far as the chip is
/// found and says what it is. The model was written from the same documents as the drivers:
/// a pass says the drivers hold together and do none of the things the documents say stop
/// the watch, not that the watch answers as the model does.
/// </summary>
internal static class Program
{
    private const uint AnswerTimeoutBit = 1u << 16;

    /// <summary>The stages a Pixel Watch 3 named when its drivers started, as its face showed them.</summary>
    private static readonly string[] s_watchStages =
    [
        "sdcc: reading the clocks",
        "sdcc: was 0 100000",
        "sdcc: clk 80000000 80004220",
        "sdcc: now 1 4221 2017",
        "sdpin: reading",
        "sdpin: was 1 1 801 1",
        "sdpin: now C4 47 1847 200",
        "sdhc: reading",
        "sdhc: ver 7202 10000072",
        "sdhc: caps 3029C8B2",
        "sdhc: reset",
        "sdhc: power",
        "sdhc: asked 2, answered 1",
        "sdhc: clock",
        "sdhc: on D00 1F800F0 A9C",
        "wl: turning the chip on",
        "wl: on, lines 1F800F0",
        "sdio: asking for a card",
        "sdio: conditions 20FFFF00",
        "sdio: card 1 A0FFFF00",
        "sdio: rev 43 id 02D0:4381",
        "bcm: function 1",
        "bcm: clock",
        "bcm: clock 68, reading",
        "bcm: chip 10214381",
    ];

    private static int Main()
    {
        FromNothing();
        AsAWatchRead();
        FromWhatFirmwareCouldLeave();
        ClocksThatDoNotStart();
        NotAController();
        ControllerThatDoesNotStart();
        PowerRequests();
        NoChip();
        OddCards();
        ChipBehindFunctionOne();
        Commands();
        Pins();

        Console.WriteLine();
        Console.WriteLine($"{Check.Passed} passed, {Check.Failed} failed");
        return Check.Failed == 0 ? 0 : 1;
    }

    private static void FromNothing()
    {
        Check.Case("The bus comes up with everything off, and the chip says what it is");
        WifiRig rig = new();
        Check.Null(rig.Bus.Start(), "the bus starts and the card is found");
        Check.Null(rig.Wifi.Start(), "the chip is the watch's");
        Check.Equal("sdcc: reading the clocks", rig.Log.Lines[0], "the first stage names the clock controller");

        Check.That(rig.Clocks.BusValue == 1 && rig.Clocks.CoreValue == 1, "the controller's two clocks are on");
        Check.Equal(0x2017u, rig.Clocks.ConfigValue, "the generator: the crystal, divided by 12, with a fraction");
        Check.That(rig.Clocks.MValue == 0x01 && rig.Clocks.NValue == 0xFC && rig.Clocks.DValue == 0xFB, "the fraction is 1 of 4");
        Check.Equal(400000u, rig.Clocks.CoreHertz, "the card's clock runs at 400 kHz");
        Check.Equal(0u, rig.Clocks.CommandValue, "the generator is not kept on by force any more");
        Check.That(rig.Log.Mentions("sdcc: was 0 0") && rig.Log.Mentions("sdcc: clk 80000000 80000000"), "the log says what the clocks were");
        Check.That(rig.Log.Mentions("sdcc: now 1 1 2017"), "and what they are");

        Check.Equal(0xC4u, rig.Pins[WifiRig.ClockPin], "pin 79: function 1, 8 mA, no pull");
        Check.Equal(0x47u, rig.Pins[WifiRig.CommandPin], "pin 78: function 1, 4 mA, pulled up");
        bool data = true;
        foreach (uint pin in WifiRig.DataPins)
        {
            data &= rig.Pins[pin] == 0x47;
        }

        Check.That(data, "pins 74 to 77: function 1, 4 mA, pulled up");
        Check.That(rig.Pins[WifiRig.PowerPin] == 0x200 && rig.Pins.DrivesHigh(WifiRig.PowerPin), "pin 33 is an output and holds the chip on");
        Check.That(rig.Pins[WifiRig.WakePin] == 0x200 && !rig.Pins.DrivesHigh(WifiRig.WakePin), "pin 42 is an output, low");
        Check.Equal(0x1u, rig.Pins[WifiRig.HostWakePin], "pin 8 is an input, pulled down");
        Check.That(rig.Log.Mentions("sdpin: was 1 1 1 1") && rig.Log.Mentions("sdpin: now C4 47 47 200"), "the log says what the pins were and are");

        Check.Equal(0x10A9Cu, rig.Controller.VendorValue, "Qualcomm's settings: their starting value, the lines marked as on 1.8 V");
        Check.Equal(0u, rig.Controller.Vendor3Value & (1u << 10), "the data buffer is in its standard place");
        Check.Equal(0x0628C8B2u, rig.Controller.Capabilities, "3.0 V is added to what the controller can do, and nothing else");
        Check.Equal(0x0D00u, rig.Controller.ControlValue & 0xFF00, "the bus is powered, at 3.0 V");
        Check.That(rig.Controller.BusPowered && rig.Controller.LastPowerAnswer == 1 && rig.Controller.PowerAnswers == 1, "the one power request was answered: done");
        Check.Equal(0u, rig.Controller.PowerMaskValue, "the power requests were read without being unmasked");
        Check.That(!rig.Bus.Host.PowerRequestsNeedMask && rig.Bus.Host.PowerRequests == 1, "the driver says so too");
        Check.That(rig.Log.Mentions("sdhc: asked 2, answered 1"), "the log says what was asked and answered");
        Check.Equal(0x000E0005u, rig.Controller.ClockValue, "the card has its clock, and data is waited for the longest");
        Check.Equal(0x007F0023u, rig.Controller.StatusEnableValue, "every status that is read is kept");
        Check.That(rig.Log.Mentions("sdhc: ver 7202 10000080") && rig.Log.Mentions("sdhc: caps 428C8B2"), "the log says what the controller is");
        Check.That(rig.Log.Mentions("sdhc: on D00 1F00000 10A9C"), "and how it stands once on, the card's lines high");

        Check.Equal(1, rig.Chip.TimesTurnedOn, "the chip was turned on once");
        Check.That(rig.Delay.Total >= 200000, $"and given its 200 ms ({rig.Delay.Total / 1000} ms waited in all)");
        Check.Equal("0:0 5:0 5:300000 5:300000 5:300000 3:0 7:10000", string.Join(" ", rig.Controller.Commands.GetRange(0, 7)), "the card is found as the specification has it");
        Check.Equal(0xA0FFFF00u, rig.Bus.Card.OperatingConditions, "the card's conditions, ready");
        Check.That(rig.Bus.Card.FunctionCount == 2 && rig.Bus.Card.RelativeAddress == 1 && rig.Bus.Card.Revision == 0x43, "two functions, address 1, revision 43");
        Check.That(rig.Bus.Card.Vendor == 0x02D0 && rig.Bus.Card.Device == 0x4381, "made by 02D0, card 4381");
        Check.That(rig.Log.Mentions("sdio: rev 43 id 02D0:4381"), "the log says who made it");

        Check.Equal(0x1A224381u, rig.Wifi.Identity, "the chip's first register");
        Check.That(rig.Wifi.ChipNumber == 0x4381 && rig.Wifi.Revision == 2 && rig.Wifi.Package == 2, "a 4381, revision 2, package 2");
        Check.Equal((byte)0x68, rig.Wifi.ClockState, "the chip's clock was there when it was read");
        Check.Equal(64u, rig.Chip.BlockLength, "function 1's blocks are 64 bytes long");
        Check.Equal((byte)0x21, rig.Chip.ClockValue, "the chip's clock is forced on, its own requests held off");
        Check.Equal(0x18000000u, rig.Chip.Window, "the window is on the start of the chip's bus");
        Check.That(rig.Chip.PullUpsWritten, "the chip's own pull-ups are turned off");
        Check.Equal("53:15000004", rig.Controller.Commands[^1], "the last command reads four bytes of function 1, a whole register at the window's start");
        Check.That(rig.Log.Mentions("bcm: chip 1A224381"), "the log says what the chip read");
        Check.That(rig.Bus.Host.Failures == 0, "no command failed");
        rig.CheckClean();
    }

    private static void AsAWatchRead()
    {
        Check.Case("The bus comes up from what a Pixel Watch 3 read, and names the stages the watch named");
        WifiRig rig = new();
        WifiWatchState.Apply(rig.Clocks, rig.Pins, rig.Controller, rig.Chip, WifiRig.DataPins[0]);
        Check.Null(rig.Bus.Start(), "the bus starts and the card is found");
        Check.Null(rig.Wifi.Start(), "the chip is the watch's");
        Check.Equal(string.Join(" | ", s_watchStages), string.Join(" | ", rig.Log.Lines), "the stages are the 25 read off the watch's face, in their order");
        Check.Equal(28, rig.Bus.Host.Commands, "commands sent, as the watch counted");
        Check.Equal(0, rig.Bus.Host.Failures, "commands lost, as on the watch");
        Check.That(rig.Wifi.ChipNumber == 0x4381 && rig.Wifi.Revision == 1 && rig.Wifi.Package == 2, "a 4381, revision 1, package 2");
        Check.That(rig.Bus.Card.Vendor == 0x02D0 && rig.Bus.Card.Device == 0x4381 && rig.Bus.Card.OperatingConditions == 0xA0FFFF00, "the card 02D0:4381, its conditions A0FFFF00");
        Check.That(!rig.Bus.HostWakeIsHigh, "the chip's wake line reads low");
        Check.Equal(0u, rig.Controller.PowerMaskValue, "the model's power request showed without its mask, which the watch did not say");
        rig.CheckClean();
    }

    private static void FromWhatFirmwareCouldLeave()
    {
        Check.Case("The bus comes up from what a firmware could leave");
        WifiRig rig = new();
        rig.Clocks.ResetValue = 1;
        rig.Clocks.BusValue = 1;
        rig.Clocks.ConfigValue = 0x100203;
        rig.Clocks.MValue = 0x7;
        rig.Pins[WifiRig.ClockPin] = 0xBCC;
        rig.Pins[WifiRig.PowerPin] = 0xA03;
        rig.Pins.SetDriven(WifiRig.PowerPin, high: true);
        rig.Controller.PowerRequestValue = 0x1;
        rig.Controller.VendorValue = 0x10A9E;
        Check.Null(rig.Bus.Start(), "the bus starts and the card is found");
        Check.Null(rig.Wifi.Start(), "the chip is the watch's");
        Check.Equal(0u, rig.Clocks.ResetValue, "the controller is let out of reset");
        Check.That(rig.Clocks.ConfigValue == 0x2017 && rig.Clocks.MValue == 0x01 && rig.Clocks.CoreHertz == 400000, "the generator is set again, to 400 kHz");
        Check.Equal(0x18C4u, rig.Pins[WifiRig.ClockPin], "pin 79, which the sensor island could own, is the processor's and the controller's");
        Check.Equal(0x1A00u, rig.Pins[WifiRig.PowerPin], "pin 33 is the processor's output, with no pull");
        Check.Equal(1, rig.Chip.TimesTurnedOn, "the chip, found on, was turned off and on again");
        Check.That(rig.Log.Mentions("sdhc: asked 1, answered 1"), "the request left pending was answered before anything was asked");
        Check.Equal(2, rig.Controller.PowerAnswers, "and the one of the power-on after it");
        Check.Equal(0x10A9Cu, rig.Controller.VendorValue, "Qualcomm's settings are started from their value again");
        rig.CheckClean();

        Check.Case("The bus comes up with the power pin's level left high and the pin not driving");
        rig = new WifiRig();
        rig.Pins.SetDriven(WifiRig.PowerPin, high: true);
        Check.Null(rig.Bus.Start(), "the bus starts and the card is found");
        Check.Equal(1, rig.Chip.TimesTurnedOn, "the pin never drove that level: the chip was turned on once, when its bus was there");
        rig.CheckClean();

        Check.Case("The bus comes up from a controller a firmware left with its bus powered");
        rig = new WifiRig();
        rig.Controller.LeavePowered();
        rig.Controller.ResetWaitsForAnswer = true;
        Check.Null(rig.Bus.Start(), "the bus starts and the card is found");
        Check.That(rig.Log.Mentions("sdhc: asked 1, answered 1"), "the reset asked for the power to be cut, and was answered while it was waited for");
        Check.That(rig.Log.Mentions("sdhc: asked 2, answered 1"), "then the power-on was");
        Check.That(rig.Controller.BusPowered && rig.Controller.PowerAnswers == 2, "the bus has power again");
        rig.CheckClean();
    }

    private static void ClocksThatDoNotStart()
    {
        Check.Case("Clock registers that keep nothing");
        WifiRig rig = new();
        rig.Clocks.IgnoresWrites = true;
        Check.Fails(rig.Bus.Start(), "enable did not take (80000000)", "the start stops there");
        NothingFurther(rig);

        Check.Case("A bus clock that does not start");
        rig = new WifiRig();
        rig.Clocks.BusClockNeverStarts = true;
        Check.Fails(rig.Bus.Start(), "sd bus clock off (80000001)", "the start stops there");
        Check.That(rig.Delay.Total >= 5000 && rig.Delay.Total <= 10000, $"after {rig.Delay.Total} us");
        NothingFurther(rig);

        Check.Case("A bus clock the hardware gates");
        rig = new WifiRig();
        rig.Clocks.BusClockGatedByHardware = true;
        Check.Null(rig.Bus.Start(), "it reads off at rest and is not waited for: the bus starts");
        Check.That(rig.Log.Mentions("sdcc: now 80000003 1 2017"), "the log has its status");
        rig.CheckClean();

        Check.Case("A generator that does not take its setting");
        rig = new WifiRig();
        rig.Clocks.GeneratorNeverSettles = true;
        Check.Fails(rig.Bus.Start(), "sd clock generator stuck (3)", "the start stops there");
        NothingFurther(rig);

        Check.Case("A generator that stays off");
        rig = new WifiRig();
        rig.Clocks.GeneratorStaysOff = true;
        Check.Fails(rig.Bus.Start(), "sd clock generator stuck (80000003)", "the start stops there");
        Check.That(rig.Log.Mentions("sdcc: generator off 80000002"), "the log says the force did not turn it on");
        NothingFurther(rig);

        Check.Case("A core clock that does not start");
        rig = new WifiRig();
        rig.Clocks.CoreClockNeverStarts = true;
        Check.Fails(rig.Bus.Start(), "sd core clock off (80000001)", "the start stops there");
        Check.Equal(0u, rig.Clocks.CommandValue, "the generator is not left forced on");
        NothingFurther(rig);
    }

    private static void NotAController()
    {
        Check.Case("A controller that says nothing of what it can do");
        WifiRig rig = new();
        rig.Controller.Capabilities = 0;
        Check.Null(rig.Bus.Start(), "the start goes on, as the watch's kernel does, and the card is found");
        Check.That(rig.Log.Mentions("sdhc: caps 0"), "the log says what was read");
        Check.Equal(0x02000000u, rig.Controller.Capabilities, "3.0 V is all it is then said to do");
        Check.Equal(0xA9Cu, rig.Controller.VendorValue, "and the lines are not marked as on 1.8 V");
        rig.CheckClean();

        Check.Case("A bus whose power does not take");
        rig = new WifiRig();
        rig.Controller.PowerNeverTakes = true;
        Check.Fails(rig.Bus.Start(), "no card answers", "the start goes on and finds no card");
        Check.That(rig.Log.Mentions("sdhc: on C00 1F00000 A9C"), "the log has the power register, with no power in it");
        Check.That(rig.Log.Mentions("sdhc: no power request 0 F"), "and says no request came");
        Check.That(rig.Ledger.Violations.Count == 0, "nothing the watch would not forgive");
    }

    private static void ControllerThatDoesNotStart()
    {
        Check.Case("A reset that never ends");
        WifiRig rig = new();
        rig.Controller.ResetNeverEnds = true;
        Check.Fails(rig.Bus.Start(), "reset never ends", "the start stops there");
        Check.That(rig.Delay.Total >= 100000 && rig.Delay.Total <= 250000, $"after {rig.Delay.Total / 1000} ms");
        Check.Equal(0, rig.Chip.TimesTurnedOn, "times the chip was turned on");
        rig.CheckClean();

        Check.Case("A clock that never settles in the controller");
        rig = new WifiRig();
        rig.Controller.InternalClockNeverSettles = true;
        Check.Fails(rig.Bus.Start(), "sd clock never settles (E0001)", "the start stops there");
        Check.Equal(0, rig.Chip.TimesTurnedOn, "times the chip was turned on");
        rig.CheckClean();

        Check.Case("A controller that has no voltage for the bus");
        rig = new WifiRig();
        rig.Controller.Capabilities = 0x0028C8B2;
        Check.Null(rig.Bus.Start(), "3.0 V is added to what it can do, and the bus starts");
        Check.Equal(0xA9Cu, rig.Controller.VendorValue, "the lines are not marked as on 1.8 V by a controller that does not say it can do it");
        rig.CheckClean();
    }

    private static void PowerRequests()
    {
        Check.Case("Power requests that only read once unmasked");
        WifiRig rig = new();
        rig.Controller.RequestsNeedMask = true;
        Check.Null(rig.Bus.Start(), "the bus starts and the card is found");
        Check.Equal(0xFu, rig.Controller.PowerMaskValue, "the requests were unmasked");
        Check.That(rig.Bus.Host.PowerRequestsNeedMask, "the driver says so");
        Check.That(rig.Controller.BusPowered, "and the request was answered");
        Check.That(rig.Ledger.Violations.Count == 0, "nothing the watch would not forgive");
        Check.That(!rig.Controller.RaisesInterrupts, "no status of the controller raises an interrupt");

        Check.Case("A controller that asks nothing when its bus is powered");
        rig = new WifiRig();
        rig.Controller.AsksNothing = true;
        Check.Fails(rig.Bus.Start(), "no card answers", "the start goes on, as the watch's kernel does, and finds no card on a bus without power");
        Check.That(rig.Log.Mentions("sdhc: no power request 0 F"), "the log says no request came, unmasked or not");
        Check.That(rig.Delay.Total <= 1000000, $"in {rig.Delay.Total / 1000} ms");
        Check.That(rig.Ledger.Violations.Count == 0, "nothing the watch would not forgive");
    }

    private static void NoChip()
    {
        Check.Case("A bus with nothing on it");
        WifiRig rig = new(withChip: false);
        Check.Fails(rig.Bus.Start(), "no card answers", "the start stops at the first question");
        Check.That(rig.Bus.Host.Failures == 1 && rig.Bus.Host.LastFailedCommand == 5, "one command failed: the question");
        Check.That((rig.Bus.Host.LastFailedStatus & AnswerTimeoutBit) != 0, "for want of an answer");
        Check.That(rig.Log.Mentions("sdio: lost 5 18000 1F00000"), "the log says which command was lost, the status then and the lines");
        Check.Fails(rig.Bus.Card.Start(), "no card answers", "asked again, the same, on a line that was let go of");
        rig.CheckClean();

        Check.Case("A chip that does not answer");
        rig = new WifiRig();
        rig.Chip.Absent = true;
        Check.Fails(rig.Bus.Start(), "no card answers", "the start stops at the first question");
        rig.CheckClean();

        Check.Case("A chip that takes longer to start than it is given");
        rig = new WifiRig();
        rig.Chip.StartMicroseconds = 400000;
        Check.Fails(rig.Bus.Start(), "no card answers", "the start stops at the first question");
        rig.CheckClean();
    }

    private static void OddCards()
    {
        Check.Case("A card that is never ready");
        WifiRig rig = new();
        rig.Chip.NotReadyAnswers = 1000;
        Check.Fails(rig.Bus.Start(), "never ready (20FFFF00)", "the start stops there");
        Check.That(rig.Delay.Total >= 1000000 && rig.Delay.Total <= 2000000, $"after {rig.Delay.Total / 1000} ms");
        rig.CheckClean();

        Check.Case("A card with no function");
        rig = new WifiRig();
        rig.Chip.Conditions = 0x00FFFF00;
        Check.Fails(rig.Bus.Start(), "no function (FFFF00)", "the start stops there");
        rig.CheckClean();

        Check.Case("A card that does not offer the usual voltages");
        rig = new WifiRig();
        rig.Chip.Conditions = 0x20018000;
        Check.Null(rig.Bus.Start(), "the bus starts and the card is found");
        Check.Equal("5:10000", rig.Controller.Commands[2], "it is told the highest voltage it offers");
        rig.CheckClean();

        Check.Case("A card that says nothing of who made it");
        rig = new WifiRig();
        rig.Chip.NoTuples = true;
        Check.Null(rig.Bus.Start(), "the bus starts and the card is found");
        Check.That(rig.Bus.Card.Vendor == 0 && rig.Bus.Card.Device == 0, "its maker reads 0");
        rig.CheckClean();

        Check.Case("Another maker's card");
        rig = new WifiRig();
        rig.Chip.Vendor = 0x1234;
        rig.Chip.Device = 0xABCD;
        rig.Chip.RelativeAddress = 0x5A5A;
        Check.Null(rig.Bus.Start(), "the bus starts and the card is found");
        Check.That(rig.Bus.Card.Vendor == 0x1234 && rig.Bus.Card.Device == 0xABCD, "its maker reads as its tuples say");
        Check.Equal(0x5A5Au, rig.Bus.Card.RelativeAddress, "its address is the one it gave");
        rig.CheckClean();
    }

    private static void ChipBehindFunctionOne()
    {
        Check.Case("A chip whose window was left elsewhere, with another function on");
        WifiRig rig = WifiRig.Started();
        rig.Chip.Window = 0x12AB8000;
        Check.Equal(SdioStatus.Done, rig.Bus.Card.WriteByte(0, 0x02, 0x04), "function 2 is turned on first");
        Check.Null(rig.Wifi.Start(), "the chip is the watch's");
        Check.Equal(0x18000000u, rig.Chip.Window, "the window is on the start of the chip's bus, all three bytes of it");
        Check.Equal((byte)0x06, rig.Chip.EnabledFunctions, "function 2 is still on beside function 1");
        rig.CheckClean();

        Check.Case("A function 1 that never comes up");
        rig = WifiRig.Started();
        rig.Chip.FunctionOneNeverReady = true;
        ulong before = rig.Delay.Total;
        Check.Fails(rig.Wifi.Start(), "function 1 never ready (0)", "the chip's start stops there");
        Check.That(rig.Delay.Total - before >= 1000000 && rig.Delay.Total - before <= 2000000, $"after {(rig.Delay.Total - before) / 1000} ms");
        rig.CheckClean();

        Check.Case("A card that refuses function 1");
        rig = WifiRig.Started();
        rig.Chip.RefusesFunctionOne = true;
        Check.Fails(rig.Wifi.Start(), "clock register failed (Refused)", "the chip's start stops there");
        rig.CheckClean();

        Check.Case("A clock register that does not keep what is written");
        rig = WifiRig.Started();
        rig.Chip.ClockRegisterReads = 0x00;
        Check.Fails(rig.Wifi.Start(), "clock register reads 0", "the chip's start stops there");
        rig.CheckClean();

        Check.Case("A chip whose clock never starts");
        rig = WifiRig.Started();
        rig.Chip.ClockNeverStarts = true;
        before = rig.Delay.Total;
        Check.Fails(rig.Wifi.Start(), "clock never starts (28)", "the chip's start stops there");
        Check.That(rig.Delay.Total - before >= 1500000 && rig.Delay.Total - before <= 3000000, $"after {(rig.Delay.Total - before) / 1000} ms");
        Check.Equal((byte)0x28, rig.Chip.ClockValue, "the clock was not forced");
        rig.CheckClean();

        Check.Case("A chip that is another one");
        rig = WifiRig.Started();
        rig.Chip.Identity = 0x16034339;
        Check.Fails(rig.Wifi.Start(), "not the watch's chip (16034339)", "the chip's start says what it read");
        Check.That(rig.Wifi.ChipNumber == 0x4339 && rig.Wifi.Revision == 3 && rig.Wifi.Package == 0, "a 4339, revision 3, package 0");
        rig.CheckClean();
    }

    private static void Commands()
    {
        Check.Case("Commands the card does not take");
        WifiRig rig = WifiRig.Started();
        SdioCard card = rig.Bus.Card;
        SdhciMsmHost host = rig.Bus.Host;
        Check.Equal(SdioStatus.Refused, card.ReadByte(3, 0, out _), "a register of a function the card does not have");
        Check.Equal(SdioStatus.Refused, card.ReadByte(1, 0x1000E, out _), "a register of a function that is not on");
        Check.Equal(0, host.Failures, "the card answered both: no command failed");

        Check.Equal(SdioStatus.BadAnswer, host.Send(5, 0, SdioAnswer.Checked, out _), "an answer with no CRC, checked");
        Check.Equal(SdioStatus.NoAnswer, host.Send(7, 0, SdioAnswer.Checked, out _), "a card told it is not the one chosen does not answer");
        Check.That(host.Failures == 2 && host.LastFailedCommand == 7 && host.LastFailedStatus == 0x18000, "the driver kept which command failed and how");
        Check.Equal(SdioStatus.NoAnswer, card.ReadByte(0, 0, out _), "nor does it answer a read");
        Check.Equal(SdioStatus.Done, host.Send(7, 1u << 16, SdioAnswer.Checked, out _), "chosen again, it answers");
        Check.Equal(SdioStatus.Done, card.ReadByte(0, 0, out byte revision), "and reads");
        Check.Equal((byte)0x43, revision, "its revision");
        Check.Equal(SdioStatus.Done, card.WriteByte(0, 0x07, 0x02), "a register is written");
        Check.Equal(SdioStatus.Done, card.ReadByte(0, 0x07, out byte written), "and read back");
        Check.Equal((byte)0x02, written, "as written");
        Check.Equal(SdioStatus.NoAnswer, card.LastFailure, "the card kept how its last failure ended");
        rig.CheckClean();

        Check.Case("Commands no card could take");
        int sent = rig.Controller.Commands.Count;
        Check.That(Throws(() => card.ReadByte(8, 0, out _)), "function 8 is refused");
        Check.That(Throws(() => card.ReadByte(0, 0x20000, out _)), "an address of 18 bits is refused");
        Check.That(Throws(() => card.ReadBytes(1, 0, [])), "a block of no byte is refused");
        Check.That(Throws(() => card.ReadBytes(1, 0, new byte[512])), "a block of 512 bytes is refused");
        Check.That(Throws(() => card.EnableFunction(0)), "function 0 is not one to turn on");
        Check.That(Throws(() => card.SetBlockLength(0, 64)), "nor one to set the block length of");
        Check.That(Throws(() => card.SetBlockLength(1, 513)), "a block length of 513 bytes is refused");
        Check.That(Throws(() => host.Receive(53, 0, SdioAnswer.Checked, new byte[513], out _)), "the controller refuses a block of 513 bytes");
        Check.Equal(sent, rig.Controller.Commands.Count, "commands sent to the controller, as before them");

        Check.Case("A controller whose clock stops");
        rig = WifiRig.Started();
        rig.Clocks.CoreClockNeverStarts = true;
        ulong before = rig.Delay.Total;
        Check.Equal(SdioStatus.HostStuck, rig.Bus.Card.ReadByte(0, 0, out _), "a command that never ends is given up");
        Check.That(rig.Delay.Total - before >= 100000 && rig.Delay.Total - before <= 400000, $"after {(rig.Delay.Total - before) / 1000} ms");
        rig.Clocks.CoreClockNeverStarts = false;
        Check.Equal(SdioStatus.Done, rig.Bus.Card.ReadByte(0, 0, out _), "with the clock back, the next one goes through");
        rig.CheckClean();
    }

    private static void Pins()
    {
        Check.Case("Pins that are not the processor's");
        WifiRig rig = new();
        Sw5100Pins pins = new(rig.Pins);
        Check.That(Throws(() => pins.DriveOutput(9, high: true)), "pin 9, the secure world's, is not made an output");
        Check.That(Throws(() => pins.SetLevel(3, high: true)), "pin 3's level is not set");
        Check.That(Throws(() => pins.IsHigh(111)), "pin 111 is not read");
        Check.That(Throws(() => pins.UseFunction(79, 1, PinPull.None, 3)), "3 mA is not a strength a pin has");
        Check.That(Throws(() => pins.UseFunction(79, 1, PinPull.None, 18)), "nor is 18 mA");
        Check.That(rig.Ledger.Violations.Count == 0, "and none of them reached the pin controller");

        Check.Case("The line the chip wakes the processor with");
        rig = WifiRig.Started();
        Check.That(!rig.Bus.HostWakeIsHigh, "reads low while the chip holds it low");
        rig.Pins.SetInput(WifiRig.HostWakePin, high: true);
        Check.That(rig.Bus.HostWakeIsHigh, "and high when it raises it");
        rig.CheckClean();
    }

    /// <summary>After a start that stopped at the clocks: the controller untouched, the chip left off.</summary>
    private static void NothingFurther(WifiRig rig)
    {
        Check.Equal(0, rig.Controller.Accesses, "registers of the controller touched");
        Check.Equal(0, rig.Chip.TimesTurnedOn, "times the chip was turned on");
        Check.Equal(0x1u, rig.Pins[WifiRig.ClockPin], "the pins are as they were");
        Check.That(rig.Ledger.Violations.Count == 0, "nothing the watch would not forgive");
    }

    private static bool Throws(Action action)
    {
        try
        {
            action();
        }
        catch (ArgumentOutOfRangeException)
        {
            return true;
        }

        return false;
    }
}
