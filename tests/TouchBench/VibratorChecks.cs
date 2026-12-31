using System;
using System.Collections.Generic;
using GlieseOS.Drivers.Bench.Models;
using GlieseOS.Drivers.Haptics;
using GlieseOS.Drivers.I2c;
using GlieseOS.Drivers.Power;
using GlieseOS.Drivers.Qualcomm;
using GlieseOS.Drivers.Spmi;

namespace GlieseOS.Tests;

/// <summary>The vibrator: its bus, the pin that lets its chip run, the chip, and which vibration is felt.</summary>
internal static class VibratorChecks
{
    private const uint Short = 1u << 27;

    private static readonly Vibration s_tick = new(0x60, 12);
    private static readonly Vibration s_knock = new(0xA0, 28);
    private static readonly Vibration s_ring = new(0x40, 400);

    public static void Run()
    {
        Started();
        Vibrates();
        Sleeps();
        ThePin();
        WhatIsWritten();
        NotStarted();
        LimitsNotKept();
        StopsByItself();
        WhichIsFelt();
        LeftAlone();
    }

    private static void Started()
    {
        Check.Case("The vibrator's chip starts");
        Rig rig = new();
        Check.Null(rig.Bus.Start(), "its bus starts");
        Check.Equal(0x107E0u | 0x800u, rig.Clocks.VoteValue, "engine 0's clock is voted for, and the votes there were kept");
        Check.That(rig.Pins.IsBusLine(4, 1) && rig.Pins.IsBusLine(5, 1), "pins 4 and 5 are the engine's, pulled up");
        Check.Null(rig.Chip.Start(), "the chip starts");
        Check.Equal("9441 01|9445 01|9444 00|9440 01|9446 80|9441 01|9445 01|9444 80|9440 01|9446 80", string.Join('|', rig.Arbiter.Written), "what was written to the power chip: pin 13 low, then high");
        Check.Equal(1, rig.Model.Restarts, "restarts");
        Check.Equal("40A260 B1", $"{rig.Chip.Kind:X} {rig.Chip.Revision:X}", "what it is");
        Check.Equal("96 5 B", $"{rig.Model[0x3800]:X} {rig.Model[0x3804]:X} {rig.Model[0x3808]:X}", "10 V, held as a limit, and 1.35 A");
        Check.Equal("810 0 AA1000C 1210", $"{rig.Model[0x2C04]:X} {rig.Model[0x2C28]:X} {rig.Model[0x6404]:X} {rig.Model[0x201C]:X}", "its own clock, and weaker under 3 V, the other bits as they were");
        Check.Equal("1FF 1FF", $"{rig.Model[0x02806FC4]:X} {rig.Model[0x02806FC8]:X}", "its pins vibrate nothing");
        Check.Equal(0, rig.Model.Played.Count, "and nothing vibrated");
        Check.That(rig.Delay.Total < 30000, $"after {rig.Delay.Total / 1000} ms");
        rig.CheckClean();
    }

    private static void Vibrates()
    {
        Check.Case("Vibrations");
        Rig rig = Rig.Started();
        Check.That(rig.Chip.Vibrate(s_tick) && rig.Chip.Vibrate(s_tick) && rig.Chip.Vibrate(s_knock) && rig.Chip.Vibrate(s_ring), "four are taken");
        Check.That(rig.Chip.Stop(), "and a stop");
        Check.Equal("150 Hz 60 12 ms|150 Hz 60 12 ms|150 Hz A0 28 ms|150 Hz 40 400 ms|stop", string.Join('|', rig.Model.Played), "what the chip did");
        rig.Model.Played.Clear();
        rig.Chip.Vibrate(new Vibration(0xFF, 41));
        rig.Chip.Vibrate(new Vibration(0xFF, 40));
        rig.Chip.Vibrate(new Vibration(0x20, 1));
        Check.Equal("150 Hz 40 40 ms|150 Hz FF 40 ms|150 Hz 20 4 ms", string.Join('|', rig.Model.Played), "one that lasts is held to the strength for it, a short one is not, and none is of no length");
        ulong before = rig.Delay.Total;
        int transfers = rig.Bus.Master.Transfers;
        rig.Chip.Vibrate(new Vibration(0x20, 1));
        Check.That(rig.Bus.Master.Transfers - transfers <= 4 && rig.Delay.Total - before < 1000, $"the same again is {rig.Bus.Master.Transfers - transfers} transfers, and {rig.Delay.Total - before} us of waiting");
        rig.CheckClean();
    }

    private static void Sleeps()
    {
        Check.Case("The chip sleeps and wakes");
        foreach (int missed in (int[])[0, 1, 4])
        {
            Rig rig = Rig.Started();
            rig.Model.CallsMissedAsleep = missed;
            rig.Chip.Rest();
            Check.That(rig.Model.IsAsleep && !rig.Chip.IsAwake, "it sleeps");
            Check.Equal(0x4Au, rig.Model[0x3808], "and forgot its limit: 4.5 A");
            Check.That(rig.Chip.Vibrate(s_tick), $"one that misses {missed} calls vibrates all the same");
            Check.Equal("150 Hz 60 12 ms", string.Join('|', rig.Model.Played), "what it did");
            Check.Equal(0xBu, rig.Model[0x3808], "with its limit again: 1.35 A");
            Check.Equal(1, rig.Model.Restarts, "restarts");
            rig.CheckClean();
        }

        Rig deaf = Rig.Started();
        deaf.Model.CallsMissedAsleep = int.MaxValue;
        deaf.Chip.Rest();
        ulong before = deaf.Delay.Total;
        Check.That(!deaf.Chip.Vibrate(s_tick) && deaf.Chip.Problem == "does not wake (NoAcknowledge)", $"one that does not wake says so ({deaf.Chip.Problem})");
        Check.That(deaf.Delay.Total - before < 10000, $"after {(deaf.Delay.Total - before) / 1000} ms, not a hang");
        Check.Equal(0, deaf.Model.Played.Count, "and nothing vibrates");
    }

    private static void ThePin()
    {
        Check.Case("The pin that lets the chip run");
        Rig rig = new();
        rig.Power[0x9445] = 0x00;
        Check.Null(rig.Bus.Start() ?? rig.Chip.Start(), "one with no strength is given one");
        Check.That(rig.Power.PinIsHigh, "and is high");

        rig = new Rig();
        rig.Power[0x9405] = 0x01;
        Check.Null(rig.Bus.Start(), "the bus starts");
        Check.Fails(rig.Chip.Start(), "no chip: NoAcknowledge at 43", "a pin of a kind whose registers are not known: the chip stays stopped");
        Check.Equal(0, rig.Arbiter.Written.Count, "and the pin is not written to");
        Check.That(rig.Log.Mentions("pin 13 of another kind (10 01)"), "the log says why");

        rig = new Rig();
        rig.Power.WriteRefusals[0x9444] = SpmiStatus.Denied;
        Check.Null(rig.Bus.Start(), "the bus starts");
        Check.Fails(rig.Chip.Start(), "no chip", "a pin that does not take its level");
        Check.That(rig.Log.Mentions("pin 13 not written (Denied)"), "the log says it");

        // A chip the boot firmware left running, and a pin that cannot be used: it is taken as it is.
        rig = new Rig();
        rig.Model.IsLetGo = null;
        rig.Power.Refusals[0x9404] = SpmiStatus.Denied;
        Check.Null(rig.Bus.Start() ?? rig.Chip.Start(), "a chip that runs already is used without its pin");
        Check.That(rig.Chip.Vibrate(s_tick), "and vibrates");
        rig.CheckClean();

        // Its voltage gone, as an RPM that lets go of what nobody asks for would leave it.
        rig = new Rig();
        rig.Model.HasVoltage = static () => false;
        Check.Null(rig.Bus.Start(), "the bus starts");
        Check.Fails(rig.Chip.Start(), "no chip", "one without its voltage is not found");
        Check.That(rig.Delay.Total < 60000, $"after {rig.Delay.Total / 1000} ms, not a hang");
    }

    private static void WhatIsWritten()
    {
        Check.Case("What may be written to the power chip");
        Rig rig = new();
        bool refused = true;
        for (int peripheral = 0; peripheral < 0x100; peripheral++)
        {
            for (byte slave = 0; slave < 16; slave++)
            {
                if ((slave, peripheral) != (0, 0x94))
                {
                    refused &= rig.Spmi.Write(slave, (ushort)((peripheral << 8) | 0x46), 0x80) == SpmiStatus.Denied;
                }
            }
        }

        Check.That(refused, "nothing but pin 13, on all sixteen devices of its bus");
        Check.Equal(0, rig.Arbiter.Written.Count + rig.Arbiter.Commands.Count, "and nothing was asked of the bus for the rest");
        Check.Equal(0, rig.Spmi.Writes, "writes counted");
        Check.Equal(SpmiStatus.Done, rig.Spmi.Write(0, 0x9441, 1), "pin 13 is");

        SpmiArbiterModel model = new(new BenchLedger(), new PowerChipModel(new BenchLedger()), environment: 5);
        SpmiArbiter other = new(model.Open(0), model.Open(1), model.Open(2), environment: 4, new FakeDelay(), new ListLog()) { Writers = model.Open(3), Writable = [0x094] };
        Check.Null(other.Start(), "another processor's arbiter starts");
        Check.Equal(SpmiStatus.Denied, other.Write(0, 0x9441, 1), "pin 13 of a processor it is not is refused");
        Check.Equal(0, model.Written.Count, "before the bus is asked");
        rig.CheckClean();
    }

    private static void NotStarted()
    {
        Check.Case("Chips that are not the one known");
        foreach ((uint kind, uint revision) in ((uint, uint)[])[(0x40A25A, 0xA1), (0x40A260, 0xB2), (0x40A270, 0xB2), (0, 0), (0xFFFFFF, 0xFF)])
        {
            Rig rig = new();
            rig.Model.Kind = kind;
            rig.Model.Revision = revision;
            Check.Null(rig.Bus.Start(), "the bus starts");
            Check.Fails(rig.Chip.Start(), $"not a chip known ({kind:X} {revision:X})", "it is refused");
            Check.Equal(0x4Au, rig.Model[0x3808], "and it is not written to");
            Check.That(!rig.Chip.IsAwake, "nor used");
            rig.CheckClean();
        }

        foreach ((uint kind, uint revision) in ((uint, uint)[])[(0x40A260, 0xA1), (0x40A260, 0xB0), (0x40A270, 0xB1)])
        {
            Rig rig = new();
            rig.Model.Kind = kind;
            rig.Model.Revision = revision;
            Check.Null(rig.Bus.Start() ?? rig.Chip.Start(), $"{kind:X} {revision:X} is taken");
        }

        Rig stuck = new();
        stuck.Model.ProgramNeverRuns = true;
        Check.Null(stuck.Bus.Start(), "the bus starts");
        Check.Fails(stuck.Chip.Start(), "its program does not run (Done, 1)", "one whose program does not run");

        stuck = new Rig();
        stuck.Model.TakesNoCommand = true;
        Check.Null(stuck.Bus.Start(), "the bus starts");
        Check.Fails(stuck.Chip.Start(), "takes no command", "one that takes no command");
        Check.That(stuck.Delay.Total < 60000, $"after {stuck.Delay.Total / 1000} ms, not a hang");
    }

    private static void LimitsNotKept()
    {
        Check.Case("A chip that does not keep its limits never vibrates");
        foreach (uint register in (uint[])[0x3800, 0x3804, 0x3808])
        {
            Rig rig = new();
            rig.Model.Stubborn.Add(register);
            Check.Null(rig.Bus.Start(), "the bus starts");
            Check.Fails(rig.Chip.Start(), "limits not kept", $"one that keeps its own {register:X}");
            rig = Rig.Started();
            rig.Chip.Rest();
            rig.Model.Stubborn.Add(register);
            Check.That(!rig.Chip.Vibrate(s_tick) && rig.Model.Played.Count == 0, $"nor one that does once it slept ({rig.Chip.Problem})");
            rig.CheckClean();
        }
    }

    private static void StopsByItself()
    {
        Check.Case("A chip that stops by itself");
        Rig rig = Rig.Started();
        for (int time = 1; time <= 4; time++)
        {
            rig.Model.Fault(Short);
            rig.Chip.Vibrate(s_tick);
            rig.Chip.Rest();
            Check.Equal(Short, rig.Chip.FaultsSeen, "what stopped it is kept");
            rig.Model.Played.Clear();
            bool vibrates = rig.Chip.Vibrate(s_tick);
            Check.That(vibrates == time <= 3 && rig.Model.Played.Count == (vibrates ? 1 : 0), time <= 3 ? $"started again, time {time}, it vibrates" : $"the fourth time it is let be ({rig.Chip.Problem})");
        }

        Check.Equal(4, rig.Model.Restarts, "restarts in all, the first one with them");
        rig.CheckClean();
    }

    private static void WhichIsFelt()
    {
        Check.Case("Which vibration is felt");
        Rig rig = Rig.Started();
        VibratorMotor motor = new(rig.Chip);
        for (int now = 1000; now < 1200; now += 10)
        {
            motor.PlayLight(s_tick, now);
        }

        Check.Equal("5 15", $"{motor.Vibrations} {motor.LeftOut}", "a light one each 40 ms at most");
        motor.Play(s_ring, 2000);
        motor.PlayLight(s_tick, 2100);
        motor.PlayLight(s_tick, 2399);
        Check.Equal(6, motor.Vibrations, "none over a ring");
        motor.Play(s_knock, 2200);
        Check.Equal(7, motor.Vibrations, "a knock is felt whatever vibrates");
        motor.Stop(2300);
        Check.Equal("150 Hz A0 28 ms", rig.Model.Played[^1], "nothing is told to stop once it is over");
        motor.Play(s_ring, 3000);
        motor.Stop(3100);
        Check.Equal("stop", rig.Model.Played[^1], "a ring that is answered stops");
        motor.PlayLight(s_tick, 3101);
        Check.Equal("150 Hz 60 12 ms", rig.Model.Played[^1], "and what scrolls is felt again");

        motor.Step(8000);
        Check.That(rig.Chip.IsAwake, "the chip is kept awake for five seconds");
        motor.Step(8113);
        Check.That(!rig.Chip.IsAwake && rig.Model.Sleeps == 1, "then sleeps");
        motor.Step(9000);
        Check.Equal(1, rig.Model.Sleeps, "once");
        rig.CheckClean();
    }

    private static void LeftAlone()
    {
        Check.Case("A vibrator that does not answer is left alone");
        Rig rig = Rig.Started();
        VibratorMotor motor = new(rig.Chip);
        motor.Play(s_tick, 1000);
        rig.Model.Absent = true;
        int before = rig.Bus.Master.Transfers;
        for (int now = 2000; now < 11000; now += 50)
        {
            motor.PlayLight(s_tick, now);
        }

        Check.Equal(3, motor.Failures, "failures in nine seconds");
        Check.That(rig.Bus.Master.Transfers - before < 60, $"{rig.Bus.Master.Transfers - before} transfers");
        rig.Model.Absent = false;
        motor.PlayLight(s_tick, 13000);
        Check.Equal(2, motor.Vibrations, "and vibrates once it is back");
        rig.CheckClean();
    }

    /// <summary>The vibrator's bus, its chip and the power chip's pin as models, and the kernel's classes over them.</summary>
    private sealed class Rig
    {
        private readonly BenchLedger _ledger = new();

        public Rig()
        {
            Clocks = new ClockControllerModel(_ledger, vote: 0x10BE0, generatorConfig: 0, engine: 0) { SlaveBusGated = true };
            Pins = new PinControllerModel(_ledger);
            Power = new PowerChipModel(_ledger);
            Arbiter = new SpmiArbiterModel(_ledger, Power, environment: 0);
            Spmi = new SpmiArbiter(Arbiter.Open(SpmiArbiter.CoreResource), Arbiter.Open(SpmiArbiter.ChannelsResource), Arbiter.Open(SpmiArbiter.ConfigurationResource), 0, Delay, new ListLog())
            {
                Writers = Arbiter.Open(SpmiArbiter.WritersResource),
                Writable = [0x094],
            };
            Spmi.Start();
            Model = new VibratorChipModel(_ledger) { IsLetGo = () => Power.PinIsHigh };
            Power.Changed = Model.Look;
            SerialEngineModel engine = new(_ledger, Clocks, Pins, 4, 5, 1, [Model]);
            Bus = new Sw5100I2cBus(engine, Clocks, Pins, new GeniI2cBoard(0, 4, 5, 1, [], bench: null), Delay, Log);
            Chip = new Cs40l26(new I2cAccess(Bus.Master, Cs40l26.Address), new Pm5100Pin(new SpmiAccess(Spmi, 0), 13), Delay, Log);
        }

        public ClockControllerModel Clocks { get; }

        public PinControllerModel Pins { get; }

        public PowerChipModel Power { get; }

        public SpmiArbiterModel Arbiter { get; }

        public SpmiArbiter Spmi { get; }

        public VibratorChipModel Model { get; }

        public Sw5100I2cBus Bus { get; }

        public Cs40l26 Chip { get; }

        public FakeDelay Delay { get; } = new();

        public ListLog Log { get; } = new();

        public static Rig Started()
        {
            Rig rig = new();
            Check.Null(rig.Bus.Start() ?? rig.Chip.Start(), "the chip starts");
            return rig;
        }

        public void CheckClean()
        {
            List<string> violations = _ledger.Violations;
            Check.That(violations.Count == 0, violations.Count == 0 ? "nothing the watch would not forgive" : $"refused: {violations[0]}");
        }
    }
}
