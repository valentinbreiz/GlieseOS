using GlieseOS.Drivers.Bench.Models;
using GlieseOS.Drivers.Power;
using GlieseOS.Drivers.Qualcomm;
using GlieseOS.Drivers.Spmi;

namespace GlieseOS.Tests;

/// <summary>The reason of a restart, which the watch's bootloader reads in a memory of the power chip.</summary>
internal static class RestartChecks
{
    private const ushort Length = 0x7144;
    private const ushort Reason = PowerChipModel.RestartReason;

    public static void Run()
    {
        Found();
        NotFound();
        AsksForFastboot();
        NotAsked();
        WhatIsWritten();
    }

    private static void Found()
    {
        Check.Case("The reason of a restart is found");
        foreach (byte parts in (byte[])[1, 4])
        {
            Rig rig = new();
            rig.Power[Length] = parts;
            Check.That(rig.Reason.Start(), $"in a memory of {parts} parts");
            Check.Equal($"pm: restart reason 01, a memory of {parts} parts", rig.Log.Lines[^1], "the log says what it was");
            Check.Equal(0, rig.Arbiter.Written.Count, "and nothing is written");
            rig.CheckClean();
        }
    }

    private static void NotFound()
    {
        Check.Case("A chip without it");
        Rig rig = new();
        rig.Power[Length] = 0;
        Check.That(!rig.Reason.Start(), "a memory too short for it");
        rig = new Rig();
        rig.Power.Refusals[Length] = SpmiStatus.Denied;
        Check.That(!rig.Reason.Start() && rig.Log.Mentions("no restart reason (Denied)"), "a memory that is not read");
        rig = new Rig();
        rig.Power.Refusals[Reason] = SpmiStatus.Failed;
        Check.That(!rig.Reason.Start() && rig.Log.Mentions("no restart reason (Failed)"), "a byte that is not read");
        Check.Equal(0, rig.Arbiter.Written.Count, "and nothing is written");
        rig.CheckClean();
    }

    private static void AsksForFastboot()
    {
        Check.Case("Fastboot is asked for");
        foreach ((byte before, byte asked) in ((byte, byte)[])[(0x01, 0x05), (0x00, 0x04), (0x02, 0x04), (0xFF, 0x05)])
        {
            Rig rig = new();
            rig.Power[Reason] = before;
            Check.Null(rig.Reason.AskForFastboot(), $"over {before:X2}");
            Check.Equal($"7148 {asked:X2}", string.Join('|', rig.Arbiter.Written), "one byte is written: reason 2 in the seven upper bits, the lowest as it was");
            Check.Equal(2, rig.Power[Reason] >> 1, "what the bootloader reads");
            rig.Reason.TakeBack();
            Check.Equal(before, rig.Power[Reason], "taken back, it is as it was");
            rig.CheckClean();
        }
    }

    private static void NotAsked()
    {
        Check.Case("Fastboot is not asked for");
        Rig rig = new();
        rig.Power.Refusals[Reason] = SpmiStatus.Failed;
        Check.Fails(rig.Reason.AskForFastboot(), "restart reason not read (Failed)", "a byte that is not read");
        Check.Equal(0, rig.Arbiter.Written.Count, "is not written");

        rig = new Rig();
        rig.Power.WriteRefusals[Reason] = SpmiStatus.Denied;
        Check.Fails(rig.Reason.AskForFastboot(), "restart reason not written (Denied)", "a byte that takes no write");
        Check.Equal((byte)0x01, rig.Power[Reason], "is as it was");

        rig = new Rig();
        rig.Power.Changed = () => rig.Power[Reason] = 0x03;
        Check.Fails(rig.Reason.AskForFastboot(), "restart reason not kept (Done, 03)", "a byte that keeps something else");
        Check.Equal("7148 05|7148 01", string.Join('|', rig.Arbiter.Written), "is put back");
        rig.CheckClean();
    }

    private static void WhatIsWritten()
    {
        Check.Case("What may be written to the power chip, with it");
        Rig rig = new();
        bool right = true;
        for (int peripheral = 0; peripheral < 0x100; peripheral++)
        {
            for (byte slave = 0; slave < 16; slave++)
            {
                if ((slave, peripheral) is not ((0, 0x94) or (0, 0x71)))
                {
                    right &= rig.Spmi.Write(slave, (ushort)((peripheral << 8) | 0x48), 0x05) == SpmiStatus.Denied;
                }
            }
        }

        Check.That(right && rig.Arbiter.Written.Count == 0, "that memory and pin 13, and nothing else on the sixteen devices of the bus");
        rig.CheckClean();
    }

    /// <summary>The power chip and its bus as models, and the reason's class over them.</summary>
    private sealed class Rig
    {
        private readonly BenchLedger _ledger = new();

        public Rig()
        {
            Power = new PowerChipModel(_ledger);
            Arbiter = new SpmiArbiterModel(_ledger, Power, environment: 0);
            Spmi = new SpmiArbiter(Arbiter.Open(SpmiArbiter.CoreResource), Arbiter.Open(SpmiArbiter.ChannelsResource), Arbiter.Open(SpmiArbiter.ConfigurationResource), 0, new FakeDelay(), new ListLog())
            {
                Writers = Arbiter.Open(SpmiArbiter.WritersResource),
                Writable = [0x094, 0x071],
            };
            Spmi.Start();
            Reason = new Pm5100RestartReason(new SpmiAccess(Spmi, 0), Log);
        }

        public PowerChipModel Power { get; }

        public SpmiArbiterModel Arbiter { get; }

        public SpmiArbiter Spmi { get; }

        public Pm5100RestartReason Reason { get; }

        public ListLog Log { get; } = new();

        public void CheckClean()
        {
            Check.That(_ledger.Violations.Count == 0, _ledger.Violations.Count == 0 ? "nothing the watch would not forgive" : $"refused: {_ledger.Violations[0]}");
        }
    }
}
