using System;
using GlieseOS.Drivers.Bench.Models;
using GlieseOS.Drivers.Power;
using GlieseOS.Drivers.Qualcomm;
using GlieseOS.Drivers.Spmi;

namespace GlieseOS.Tests;

/// <summary>The memory of the power chip nothing uses, which is looked at and never written to.</summary>
internal static class MemoryChecks
{
    private const ushort Length = PowerChipModel.SpareMemory + 4;

    /// <summary>The first channel of the model that is something's.</summary>
    private const int FirstChannel = 5;

    public static void Run()
    {
        Check.Case("The power chip's memory that nothing uses");
        Look("pm: memory 8600, 4 parts, 0 bytes held, ours", "an empty one: its head is not counted", static _ => { });
        Look("pm: memory 8600, 4 parts, 3 bytes held, ours", "one that holds something, its first and last bytes included", static chip =>
        {
            chip[PowerChipModel.SpareMemory + 8] = 1;
            chip[PowerChipModel.SpareMemory + 60] = 0xFF;
            chip[PowerChipModel.SpareMemory + PowerChipModel.SpareMemoryBytes - 1] = 2;
        });
        Look("pm: memory 8600, 1 parts, 0 bytes held, ours", "a short one is read as far as it goes", static chip =>
        {
            chip[Length] = 1;
            chip[PowerChipModel.SpareMemory + 32] = 1;
        });
        Look("pm: memory 8600 of 0 parts", "one with no length", static chip => chip[Length] = 0);
        Look("pm: memory 8600 of 5 parts", "one longer than they are", static chip => chip[Length] = 5);
        Look("pm: no memory 8600 (Denied)", "one that is not read", static chip => chip.Refusals[Length] = SpmiStatus.Denied);
        Look("pm: memory 8600 not read at 64 (Failed)", "one that is read in part", static chip => chip.Refusals[PowerChipModel.SpareMemory + 64] = SpmiStatus.Failed);
        Look("pm: memory 8600, 4 parts, 0 bytes held, not ours", "one that is another processor's to write to", static _ => { }, isOwn: false);
    }

    private static void Look(string said, string text, Action<PowerChipModel> change, bool isOwn = true)
    {
        BenchLedger ledger = new();
        PowerChipModel chip = new(ledger);
        change(chip);
        SpmiArbiterModel arbiter = new(ledger, chip, environment: 0);
        if (!isOwn)
        {
            // The channels of the processor come after another's, which are as many with the other device's.
            int own = FirstChannel + PowerChipModel.Peripherals.Length + 1 + Array.IndexOf(PowerChipModel.Peripherals, (byte)(PowerChipModel.SpareMemory >> 8));
            arbiter.SetPeripheral(own, 0);
        }

        SpmiArbiter bus = new(arbiter.Open(SpmiArbiter.CoreResource), arbiter.Open(SpmiArbiter.ChannelsResource), arbiter.Open(SpmiArbiter.ConfigurationResource), 0, new FakeDelay(), new ListLog())
        {
            Writers = arbiter.Open(SpmiArbiter.WritersResource),
            Writable = [0x094, 0x071],
        };
        bus.Start();
        ListLog log = new();
        Pm5100Memory.Look(new SpmiAccess(bus, 0), log);
        Check.Equal(said, log.Lines[^1], text);
        Check.That(arbiter.Written.Count == 0 && bus.Write(0, PowerChipModel.SpareMemory + 8, 1) == SpmiStatus.Denied, "and nothing is written, nor could be");
        Check.That(!isOwn || ledger.Violations.Count == 0, "nothing the watch would not forgive");
    }
}
