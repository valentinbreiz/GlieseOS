using System;
using System.Collections.Generic;
using GlieseOS.Drivers.Bench.Models;
using GlieseOS.Drivers.Power;
using GlieseOS.Drivers.Qualcomm;
using GlieseOS.Drivers.Spmi;
using GlieseOS.Hardware;

namespace GlieseOS.Tests;

/// <summary>
/// The battery as the power chip says it, through the arbiter of its bus, against models of
/// both. The models were written from the same documents as the drivers: a pass says that the
/// drivers read what the documents name and write nothing, not that the watch answers so.
/// </summary>
internal static class BatteryChecks
{
    private const byte Chip = 0;

    /// <summary>The number the arbiter knows the processor by: the watch's, and another to see that it counts.</summary>
    private const uint Environment = 0;
    private const uint OtherEnvironment = 3;

    public static void Run()
    {
        Arbiter();
        OddArbiters();
        Reads();
        BadReads();
        Battery();
        CrownKey();
        OddBatteries();
        Profiles();
        WatchUnplugged();
        WholeCharges();
        OddReadings();
        Texts();
    }

    private static void Arbiter()
    {
        foreach (uint environment in (uint[])[Environment, OtherEnvironment])
        {
            Check.Case($"The arbiter of the power chip's bus, for processor {environment}");
            Rig rig = new(environment);
            Check.Null(rig.Arbiter.Start(), "it is read");
            Check.Equal(0x50010000u, rig.Arbiter.VersionNumber, "its version");
            Check.Equal(38u, rig.Arbiter.Channels, "its channels, the other bits of the register left out");
            Check.Equal(11, rig.Arbiter.Peripherals, "its peripherals, each counted once");
            Check.Equal(0, rig.Model.Commands.Count, "nothing is asked of the bus yet");
            Check.Equal("spmi: reading the arbiter|spmi: version 50010000, 38 channels|spmi: 11 peripherals", string.Join('|', rig.Log.Lines), "what it says on the way");
            byte[] kind = new byte[1];
            Check.Equal(SpmiStatus.Done, rig.Arbiter.Read(Chip, 0x0104, kind), "a register is read");
            Check.Equal((byte)0x51, kind[0], "as the chip holds it");
            rig.CheckClean();
        }
    }

    private static void OddArbiters()
    {
        Check.Case("Arbiters that are not the one known");
        foreach (uint version in (uint[])[0, 0x20010000, 0x30000000, 0x4FFFFFFF, 0x70000000, 0xFFFFFFFF])
        {
            Rig rig = new(Environment);
            rig.Model.Version = version;
            Check.Fails(rig.Arbiter.Start(), $"another version ({version:X})", "it is refused");
            Check.Equal(1, rig.Model.Accesses, "and nothing but its version is read");
        }

        Rig last = new(Environment);
        last.Model.Version = 0x6FFFFFFF;
        Check.Null(last.Arbiter.Start(), "a later one with the same registers is taken");
        foreach (uint count in (uint[])[0, 513, 0x7FF])
        {
            Rig rig = new(Environment);
            rig.Model.ChannelCount = count;
            Check.Fails(rig.Arbiter.Start(), $"with {count} channels", "it is refused");
            Check.Equal(2, rig.Model.Accesses, "and its table is not read");
        }

        Rig full = new(Environment);
        full.Model.ChannelCount = 512;
        Check.Null(full.Arbiter.Start(), "one with as many channels as the table has room for is taken");
        full.CheckClean();

        Rig empty = new(Environment);
        for (int i = 0; i < 38; i++)
        {
            empty.Model.SetPeripheral(i, 0);
        }

        Check.Fails(empty.Arbiter.Start(), "no peripheral", "one whose table says nothing is refused");
        byte[] read = new byte[1];
        Check.Equal(SpmiStatus.NoPeripheral, empty.Arbiter.Read(Chip, 0x0104, read), "and nothing is asked of it");
        Check.Equal(0, empty.Model.Commands.Count, "commands it was given");
    }

    private static void Reads()
    {
        Check.Case("What a read asks and takes");
        Rig rig = Rig.Started();
        for (int i = 0; i < 0x100; i++)
        {
            rig.Chip[(ushort)(0x2800 + i)] = (byte)(i ^ 0xA5);
        }

        bool each = true;
        for (int length = 1; length <= ISpmiBus.MostBytes; length++)
        {
            for (int register = 0; register + length <= 0x100; register++)
            {
                byte[] read = new byte[length];
                each &= rig.Arbiter.Read(Chip, (ushort)(0x2800 + register), read) == SpmiStatus.Done;
                for (int i = 0; i < length; i++)
                {
                    each &= read[i] == (byte)((register + i) ^ 0xA5);
                }
            }
        }

        Check.That(each, "one to eight bytes at each register of a peripheral are the chip's");
        rig.Model.Commands.Clear();
        rig.Arbiter.Read(Chip, 0x4FA0, new byte[6]);
        Check.Equal("8000A05", rig.Model.Commands[0].ToString("X"), "the command of six bytes at 4FA0");
        rig.CheckClean();

        Check.Case("Reads that are not made");
        int commands = rig.Model.Commands.Count;
        int reads = rig.Arbiter.Reads;
        Check.That(Throws(() => rig.Arbiter.Read(Chip, 0x4FA0, [])), "of no byte");
        Check.That(Throws(() => rig.Arbiter.Read(Chip, 0x4FA0, new byte[9])), "of nine");
        Check.That(Throws(() => rig.Arbiter.Read(Chip, 0x4FFC, new byte[5])), "past the end of a peripheral");
        Check.That(Throws(() => rig.Arbiter.Read(16, 0x4FA0, new byte[1])), "of a device 16");
        Check.Equal(reads, rig.Arbiter.Reads, "none is counted");
        Check.Equal(SpmiStatus.NoPeripheral, rig.Arbiter.Read(Chip, 0x5000, new byte[1]), "of a peripheral the arbiter does not know");
        Check.Equal(SpmiStatus.NoPeripheral, rig.Arbiter.Read(2, 0x4FA0, new byte[1]), "of a device it does not know");
        Check.Equal(commands, rig.Model.Commands.Count, "nothing was asked of the bus");
        Check.That(rig.Arbiter.Failures == 2 && rig.Arbiter.LastFailure == SpmiStatus.NoPeripheral && rig.Arbiter.LastFailedAddress == 0x4FA0, "the last two are counted as lost, and the last is kept");
        rig.CheckClean();
    }

    private static void BadReads()
    {
        Check.Case("Reads that do not end well");
        foreach (SpmiStatus status in (SpmiStatus[])[SpmiStatus.Denied, SpmiStatus.Failed, SpmiStatus.Dropped])
        {
            Rig rig = Rig.Started();
            rig.Chip.Refusals[0x4F08] = status;
            byte[] read = [7];
            Check.Equal(status, rig.Arbiter.Read(Chip, 0x4F08, read), "it says how it ended");
            Check.That(read[0] == 7 && rig.Arbiter.Failures == 1 && rig.Arbiter.LastFailure == status, "and gives nothing for the register");
            Check.Equal(SpmiStatus.Done, rig.Arbiter.Read(Chip, 0x4F09, read), "the next one goes through");
            rig.CheckClean();
        }

        Rig slow = Rig.Started();
        slow.Model.LooksACommand = 999;
        Check.Equal(SpmiStatus.Done, slow.Arbiter.Read(Chip, 0x4F08, new byte[1]), "a read of almost a millisecond is waited for");
        slow.Model.LooksACommand = 1000;
        ulong before = slow.Delay.Total;
        Check.Equal(SpmiStatus.Timeout, slow.Arbiter.Read(Chip, 0x4F08, new byte[1]), "a longer one is not");
        Check.Equal(1000ul, slow.Delay.Total - before, "microseconds it was waited for");
        slow.Model.NeverDone = true;
        Check.Equal(SpmiStatus.Timeout, slow.Arbiter.Read(Chip, 0x4F08, new byte[1]), "one that never ends is given up");
        slow.CheckClean();
    }

    private static void Battery()
    {
        Check.Case("The battery of a watch on its charger");
        Rig rig = Rig.Started();
        Pm5100 chip = rig.PowerChip();
        Check.Null(chip.Start(), "the power chip is known");
        Check.That(chip.Kind == 0x51 && chip.Model == 0x7E && chip.MajorRevision == 2 && chip.MinorRevision == 0, "what it is, and its revision");
        Check.Equal(38, chip.BatteryKilohms, "the resistor of its battery, in kilohms");
        BatteryReading battery = chip.Read();
        Check.Equal(string.Empty, battery.Lost, "all is read");
        Check.Equal(4319, battery.Millivolts, "millivolts");
        Check.Equal(-59992, battery.Microamperes, "microamperes, below zero into the battery");
        Check.Equal(4301, battery.MillivoltsAtPowerOn, "millivolts when it was turned on");
        Check.Equal(12022, battery.MicroamperesAtPowerOn, "microamperes then, out of the battery");
        Check.That(battery.GaugeIsOn && battery.GaugeMeasures && battery.HasBattery, "the gauge is on, measures, and has a battery");
        Check.That(battery.Status1 == 0x80 && battery.Status2 == 0x00 && battery.Status3 == 0x03 && battery.Switch == 0x80, "its registers");
        Check.That(battery.ChargerState == ChargerState.Taper && battery.IsPluggedIn, "the charger nears its end, plugged in");
        Check.That(battery.Charger == 0x04 && battery.Input == 0x11 && battery.PowerPath == 0xA1 && battery.Temperature == 0x00, "the charger's registers");
        Check.Equal("pm: asking the chip what it is|pm: chip 51 7E, revision 2.0|pm: reading the gauge|pm: gauge 80 0 3, switch 80|pm: 56AF FC29, 4319 mV|pm: battery of 38 kOhm|pm: keys of kind 9", string.Join('|', rig.Log.Lines.GetRange(3, 7)), "what the start says");
        rig.CheckClean();

        Check.Case("Off its charger, and other figures");
        rig.Chip[0x2606] = 0xFF;
        rig.Chip[0x2910] = 0xFE;
        rig.Chip.SetMeasure(0x4FA0, 0xFFFF, 0x8000);
        battery = chip.Read();
        Check.That(battery.ChargerState == ChargerState.Off && !battery.IsPluggedIn, "no other bit is taken for the state or for the plug");
        Check.That(battery.Millivolts == 12755 && battery.Microamperes == -1999831, $"the largest figures of the gauge: {battery.Millivolts} mV, {battery.Microamperes} uA");
        rig.Chip.SetMeasure(0x4FA0, 0, 0x7FFF);
        battery = chip.Read();
        Check.That(battery.Millivolts == 0 && battery.Microamperes == 1999770, "and the others");
        for (int state = 0; state < 8; state++)
        {
            rig.Chip[0x2606] = (byte)state;
            Check.Equal((ChargerState)state, chip.Read().ChargerState, $"state {state}");
        }

        rig.CheckClean();
    }

    private static void CrownKey()
    {
        Check.Case("The crown, which is the power chip's key");
        Rig rig = Rig.Started();
        Pm5100 chip = rig.PowerChip();
        Check.Null(chip.Start(), "the chip starts");
        Check.That(chip.HasCrownKey, "it has the key");
        foreach ((byte register, bool expected) in ((byte, bool)[])[(0x00, false), (0x80, true), (0x40, false), (0xC0, true), (0x7F, false)])
        {
            rig.Chip[0x1310] = register;
            SpmiStatus status = chip.ReadCrownKey(out bool pressed);
            Check.That(status == SpmiStatus.Done && pressed == expected, $"{register:X2} is {(expected ? "pressed" : "not pressed")}");
        }

        rig.Chip[0x1310] = 0x80;
        rig.Chip.Refusals[0x1310] = SpmiStatus.Failed;
        Check.That(chip.ReadCrownKey(out bool lost) == SpmiStatus.Failed && !lost, "a look that fails says so");
        rig.CheckClean();

        foreach ((byte kind, bool expected) in ((byte, bool)[])[(0x01, false), (0x04, false), (0x08, true), (0x09, true), (0x00, false)])
        {
            rig = Rig.Started();
            rig.Chip[0x1305] = kind;
            chip = rig.PowerChip();
            Check.Null(chip.Start(), $"keys of kind {kind}: the battery is still read");
            Check.Equal(expected, chip.HasCrownKey, "whether the key is read");
        }
    }

    private static void OddBatteries()
    {
        Check.Case("A gauge that is off, or has no battery");
        Rig rig = Rig.Started();
        Pm5100 chip = rig.PowerChip();
        rig.Chip[0x4F46] = 0x7F;
        rig.Chip[0x4F08] = 0x7F;
        rig.Chip[0x4F09] = 0x04;
        Check.Null(chip.Start(), "the chip is known still");
        BatteryReading battery = chip.Read();
        Check.That(!battery.GaugeIsOn && !battery.GaugeMeasures && !battery.HasBattery, "and the gauge says so");
        rig.Chip[0x4F09] = 0xFB;
        Check.That(chip.Read().HasBattery, "no other bit is taken for a battery that is missing");

        Check.Case("Registers the chip does not let read");
        rig = Rig.Started();
        chip = rig.PowerChip();
        rig.Chip.Refusals[0x4F70] = SpmiStatus.Denied;
        rig.Chip.Refusals[0x2606] = SpmiStatus.Failed;
        Check.Null(chip.Start(), "the chip is known still");
        battery = chip.Read();
        Check.Equal("4F70 Denied, 2606 Failed", battery.Lost, "they are named");
        Check.That(battery.MillivoltsAtPowerOn == 0 && battery.Charger == 0 && battery.Millivolts == 4319 && battery.IsPluggedIn, "they are 0, and the others are read");
        Check.That(rig.Log.Mentions("pm: lost 4F70 Denied, 2606 Failed"), "the start says so");
        rig.CheckClean();

        rig.Chip.Refusals[0x7745] = SpmiStatus.Denied;
        Check.Null(chip.Start(), "nor is the battery's resistor needed");
        Check.That(chip.BatteryKilohms == 0 && rig.Log.Mentions("pm: battery of 0 kOhm, lost 7745 Denied"), "it is 0, and the start says so");

        Check.Case("Something else on the bus");
        rig = Rig.Started();
        rig.Chip[0x0104] = 0x00;
        Check.Fails(rig.PowerChip().Start(), "not a power chip (0)", "it is not taken for one");
        Check.Equal(1, rig.Model.Commands.Count, "and nothing more is asked of it");
        rig = Rig.Started();
        rig.Chip.Refusals[0x0102] = SpmiStatus.Denied;
        Check.Fails(rig.PowerChip().Start(), "no identity (Denied)", "nor one that does not say what it is");
        Check.Equal(1, rig.Model.Commands.Count, "and nothing more is asked of it");
    }

    private static void Profiles()
    {
        Check.Case("The two batteries the watch comes with");
        foreach ((int kilohms, BatteryProfile? battery) in ((int, BatteryProfile?)[])[(0, null), (33, null), (34, BatteryProfile.First), (39, BatteryProfile.First), (44, BatteryProfile.First), (45, null), (47, null), (48, BatteryProfile.Second), (56, BatteryProfile.Second), (64, BatteryProfile.Second), (65, null), (0xFFFF, null)])
        {
            Check.That(ReferenceEquals(BatteryProfile.Of(kilohms), battery), $"{kilohms} kilohms is {(battery is null ? "neither's" : $"the one of {battery.Identifier}")}");
        }

        foreach (BatteryProfile battery in (BatteryProfile[])[BatteryProfile.First, BatteryProfile.Second])
        {
            bool rises = true;
            for (int millivolts = 2500; millivolts < 5000; millivolts++)
            {
                double step = battery.PercentAt(millivolts + 1) - battery.PercentAt(millivolts);
                rises &= step >= 0 && step < 1;
            }

            Check.That(rises, $"{battery.Identifier}: more voltage is more charge, with no jump");
            Check.That(battery.PercentAt(2500) == 0 && battery.PercentAt(0) == 0 && battery.PercentAt(5000) == 100, $"{battery.Identifier}: from 0 to 100");
        }

        Near(75, BatteryProfile.First.PercentAt(4188), 0.01, "a point of the first");
        Near(87.27, BatteryProfile.First.PercentAt(4337), 0.01, "between two of its points");
        Near(80, BatteryProfile.Second.PercentAt(4185), 0.01, "a point of the second");
    }

    /// <summary>What the watch read when its charger was taken off, a reading each five seconds.</summary>
    private static void WatchUnplugged()
    {
        Check.Case("The watch taken off its charger, by its own readings");
        (ushort Voltage, ushort Current)[] charging = [(0x584D, 0xEA55), (0x5861, 0xEA1E), (0x5871, 0xEA64), (0x5881, 0xEA2D), (0x588B, 0xEA84), (0x589C, 0xEA99), (0x58D1, 0xEA16), (0x58D8, 0xEA34)];
        (ushort Voltage, ushort Current)[] off = [(0x559D, 0x06D7), (0x5538, 0x0737), (0x54F7, 0x0706), (0x54C3, 0x06FA), (0x549A, 0x0709), (0x5472, 0x0711), (0x5462, 0x06C5), (0x544B, 0x06AD), (0x543A, 0x06B1), (0x5424, 0x0705)];
        BatteryEstimate estimate = new(BatteryProfile.First);
        long now = 5000;
        foreach ((ushort voltage, ushort current) in charging)
        {
            estimate.Take(Reading(voltage, current, 0x83, 0x11), now);
            now += 5000;
        }

        int before = estimate.Shown;
        double highest = 0;
        bool steady = true;
        foreach ((ushort voltage, ushort current) in off)
        {
            estimate.Take(Reading(voltage, current, 0x07, 0x04), now);
            now += 5000;
            highest = Math.Max(highest, estimate.PercentByVoltage);
            steady &= estimate.Shown == before;
        }

        Near(79.4, before, 1, "what it showed on the charger");
        Check.That(highest > 85, $"the voltage alone said {highest:F1} just after");
        Check.That(steady, $"what is shown stayed the same: {before} then {estimate.Shown}");
        Near(4246, estimate.RestMillivolts, 1, "the voltage at rest at the end, in millivolts");
    }

    /// <summary>A battery emptied, then filled, a reading each two seconds: a model whose voltage lags behind its current.</summary>
    private static void WholeCharges()
    {
        foreach (BatteryProfile battery in (BatteryProfile[])[BatteryProfile.First, BatteryProfile.Second])
        {
            Check.Case($"A whole discharge then a whole charge, of the battery of {battery.Identifier}");
            foreach ((double drawn, double held, string what) in ((double, double, string)[])[(0.110, 1.00, "as the watch draws"), (0.110, 0.85, "of a worn battery"), (0.400, 1.00, "at a high current")])
            {
                (double worst, bool oneWay, int last) = Run(battery, 100, drawn, battery.Capacity * held);
                Check.That(worst <= 4 && last == 0, $"emptied {what}: {worst:F1} percent off at worst, {last} at the end");
                Check.That(oneWay, "the number only goes down");
                (worst, oneWay, last) = Run(battery, 0, -0.150, battery.Capacity * held);
                // The last points of a worn battery come with the charger, once it says that it is done.
                Check.That(worst <= 4 && last >= 98, $"filled: {worst:F1} percent off at worst, {last} at the end");
                Check.That(oneWay, "the number only goes up");
            }
        }
    }

    private static (double Worst, bool OneWay, int Last) Run(BatteryProfile battery, double percent, double amperes, double capacity)
    {
        const double Seconds = 2;
        const double LagSeconds = 60;
        BatteryEstimate estimate = new(battery);
        double lag = 0;
        double worst = 0;
        bool oneWay = true;
        long now = 0;
        int shown = -1;
        while (percent is >= 0 and <= 100)
        {
            // A fifth of what the current takes from the voltage comes late.
            lag += ((amperes * battery.Milliohms * 0.2) - lag) * Seconds / LagSeconds;
            double millivolts = RestAt(battery, percent) - (amperes * battery.Milliohms * 0.8) - lag;
            estimate.Take(Reading((ushort)(millivolts / 0.19463), (ushort)(short)(amperes * 1000000 / 61.03), 0x03, (byte)(amperes < 0 ? 0x01 : 0x00)), now);
            worst = Math.Max(worst, Math.Abs(estimate.Percent - percent));
            oneWay &= shown < 0 || (amperes > 0 ? estimate.Shown <= shown : estimate.Shown >= shown);
            shown = estimate.Shown;
            now += (long)(Seconds * 1000);
            percent -= amperes * 1000 * Seconds / 3600 / capacity * 100;
        }

        return (worst, oneWay, shown);
    }

    /// <summary>The voltage at rest for a percentage, looked for in the profile.</summary>
    private static double RestAt(BatteryProfile battery, double percent)
    {
        double low = 2900;
        double high = 4500;
        for (int i = 0; i < 40; i++)
        {
            double middle = (low + high) / 2;
            if (battery.PercentAt(middle) < percent)
            {
                low = middle;
            }
            else
            {
                high = middle;
            }
        }

        return low;
    }

    private static void OddReadings()
    {
        Check.Case("Readings that say nothing of the battery");
        BatteryEstimate estimate = new(BatteryProfile.First);
        Check.That(!estimate.Take(Reading(0, 0, 0, 0), 0) && !estimate.IsKnown, "a voltage of 0 is no reading");
        Check.That(!estimate.Take(Reading(0x5424, 0, 0, 0, status1: 0x7F), 0), "nor is a gauge that does not measure");
        Check.That(!estimate.Take(Reading(0x5424, 0, 0, 0, status2: 0x04), 0) && !estimate.IsKnown, "nor one with no battery");
        Check.That(estimate.Take(Reading(0x5311, 0, 0x07, 0x04), 1000) && estimate.IsKnown, "one with nothing drawn is");
        Near(70.9, estimate.Percent, 0.1, "what it comes to");
        Check.Equal(70, estimate.Shown, "what is shown: the last 3 percent are kept back");
        double percent = estimate.Percent;
        Check.That(!estimate.Take(Reading(0, 0, 0, 0), 2000) && estimate.Percent == percent && estimate.Shown == 70, "a bad one later changes nothing");
        estimate.Take(Reading(0x4000, 0, 0x07, 0x04), 1000);
        Check.Equal(percent, estimate.Percent, "nor does one made at the same time as the last");

        Check.Case("A number that goes against the current");
        estimate = new BatteryEstimate(BatteryProfile.First);
        estimate.Take(Reading(0x5311, 0x0008, 0x07, 0x04), 0);
        Check.Equal(70, estimate.Shown, "what is shown first");
        estimate.Take(Reading(0x5380, 0x0008, 0x07, 0x04), 2000);
        Check.That(estimate.Percent > 72 && estimate.Shown == 70, $"more charge is not shown while the watch draws on it: {estimate.Percent:F1}, {estimate.Shown}");
        estimate.Take(Reading(0x5380, 0xFFF8, 0x03, 0x01), 4000);
        Check.Equal(72, estimate.Shown, "it is once it is charged");
        estimate.Take(Reading(0x5311, 0xFFF8, 0x03, 0x01), 1000000);
        Check.Equal(72, estimate.Shown, "less is not shown then");
        estimate.Take(Reading(0x5000, 0xFFF8, 0x03, 0x01), 9000000);
        Check.That(estimate.Shown < 69, $"but what was wrong by more than 3 is put right: {estimate.Shown}");

        Check.Case("A charge between two numbers");
        estimate = new BatteryEstimate(BatteryProfile.First);
        estimate.Take(Reading(0x5329, 0, 0x07, 0x04), 0);
        Check.Equal(70, estimate.Shown, "just under the middle");
        estimate.Take(Reading(0x5335, 0, 0x07, 0x04), 2000);
        Check.That(estimate.Percent > 71.455 && estimate.Shown == 70, $"just over it, the number stays: {estimate.Percent:F2}, {estimate.Shown}");
        estimate.Take(Reading(0x5380, 0, 0x07, 0x04), 4000);
        Check.Equal(71, estimate.Shown, "well over it, it changes");

        Check.Case("A charger that says the battery is full");
        estimate = new BatteryEstimate(BatteryProfile.First);
        estimate.Take(Reading(0x5900, 0, 0x05, 0x04), 3000);
        Check.That(estimate.Shown < 100, "not while it is unplugged");
        estimate.Take(Reading(0x5900, 0, 0x04, 0x01), 5000);
        Check.That(estimate.Shown < 100, "nor while it still charges");
        estimate.Take(Reading(0x5900, 0, 0x85, 0x01), 7000);
        Check.That(estimate.Shown == 100 && estimate.Percent == 100, "it is full once the charger is done");
        estimate.Take(Reading(0x5900, 0x0700, 0x07, 0x04), 9000);
        Check.Equal(100, estimate.Shown, "and is still just after");

        Check.Case("An empty battery");
        estimate = new BatteryEstimate(BatteryProfile.First);
        estimate.Take(Reading(0x4300, 0, 0x07, 0x04), 0);
        Check.That(estimate.Shown == 0 && estimate.Percent is > 0 and < 3, $"shows 0 with {estimate.Percent:F1} percent left");
    }

    private static void Texts()
    {
        Check.Case("The battery as a screen and an app read it");
        Says(Reading(0x5424, 0x0705, 0x07, 0x04), 110, ChargeState.OffCharger);
        Says(Reading(0x58D8, 0xEA34, 0x83, 0x11), -341, ChargeState.Charging);
        Says(Reading(0x5038, 0x0008, 0x01, 0x01), 0, ChargeState.Charging);
        Says(Reading(0x506D, 0x0009, 0x02, 0x01), 1, ChargeState.Charging);
        Says(Reading(0x5424, 0x0000, 0x04, 0x01), 0, ChargeState.Charging);
        Says(Reading(0x5424, 0x0000, 0x05, 0x01), 0, ChargeState.Full);
        Says(Reading(0x5424, 0x0000, 0x00, 0x01), 0, ChargeState.Full);
        Says(Reading(0x5424, 0x0000, 0x06, 0x01), 0, ChargeState.NotCharging);
        Says(Reading(0x5424, 0x0000, 0x07, 0x01), 0, ChargeState.NotCharging);
    }

    private static void Says(BatteryReading reading, int milliamperes, ChargeState charge)
    {
        BatteryStatus status = new() { Percent = 79, Reading = reading };
        Check.Equal($"79%, {milliamperes}, {charge}", $"{status.PercentText}, {status.Milliamperes}, {status.Charge}", $"{milliamperes} mA, {charge}");
    }

    private static void Near(double expected, double actual, double within, string what)
    {
        Check.That(Math.Abs(expected - actual) <= within, $"{what}: {actual:F2}, {expected} within {within}");
    }

    private static BatteryReading Reading(ushort voltage, ushort current, byte charger, byte input, byte status1 = 0x80, byte status2 = 0x01)
    {
        return new BatteryReading
        {
            Status1 = status1,
            Status2 = status2,
            Status3 = 0x05,
            Switch = 0x80,
            Voltage = voltage,
            Current = (short)current,
            VoltageAtPowerOn = 0,
            CurrentAtPowerOn = 0,
            Charger = charger,
            Input = input,
            PowerPath = 0,
            Temperature = 0,
            Lost = string.Empty,
        };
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

    /// <summary>The drivers over the models.</summary>
    private sealed class Rig
    {
        private readonly BenchLedger _ledger = new();

        public PowerChipModel Chip { get; }

        public SpmiArbiterModel Model { get; }

        public SpmiArbiter Arbiter { get; }

        public FakeDelay Delay { get; } = new();

        public ListLog Log { get; } = new();

        public Rig(uint environment)
        {
            Chip = new PowerChipModel(_ledger);
            Model = new SpmiArbiterModel(_ledger, Chip, environment);
            Arbiter = new SpmiArbiter(
                Model.Open(SpmiArbiter.CoreResource),
                Model.Open(SpmiArbiter.ChannelsResource),
                Model.Open(SpmiArbiter.ConfigurationResource),
                environment,
                Delay,
                Log);
        }

        public static Rig Started()
        {
            Rig rig = new(Environment);
            rig.Arbiter.Start();
            return rig;
        }

        public Pm5100 PowerChip()
        {
            return new Pm5100(new SpmiAccess(Arbiter, BatteryChecks.Chip), Log);
        }

        public void CheckClean()
        {
            List<string> violations = _ledger.Violations;
            Check.That(violations.Count == 0, violations.Count == 0 ? "nothing the watch would not forgive" : $"refused: {violations[0]}");
        }
    }
}
