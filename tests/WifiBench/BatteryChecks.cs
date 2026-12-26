using System;
using System.Collections.Generic;
using GlieseOS.Drivers.Bench;
using GlieseOS.Drivers.Power;
using GlieseOS.Drivers.Qualcomm;
using GlieseOS.Drivers.Spmi;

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
        OddBatteries();
    }

    private static void Arbiter()
    {
        foreach (uint environment in (uint[])[Environment, OtherEnvironment])
        {
            Check.Case($"The arbiter of the power chip's bus, for processor {environment}");
            Rig rig = new(environment);
            Check.Null(rig.Arbiter.Start(), "it is read");
            Check.Equal(0x50010000u, rig.Arbiter.VersionNumber, "its version");
            Check.Equal(26u, rig.Arbiter.Channels, "its channels, the other bits of the register left out");
            Check.Equal(7, rig.Arbiter.Peripherals, "its peripherals, each counted once");
            Check.Equal(0, rig.Model.Commands.Count, "nothing is asked of the bus yet");
            Check.Equal("spmi: reading the arbiter|spmi: version 50010000, 26 channels|spmi: 7 peripherals", string.Join('|', rig.Log.Lines), "what it says on the way");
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
        for (int i = 0; i < 26; i++)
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
        Check.Equal("pm: asking the chip what it is|pm: chip 51 7E, revision 2.0|pm: reading the gauge|pm: gauge 80 0 3, switch 80|pm: 56AF FC29, 4319 mV", string.Join('|', rig.Log.Lines.GetRange(3, 5)), "what the start says");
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
