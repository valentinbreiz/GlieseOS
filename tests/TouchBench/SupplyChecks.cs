using System;
using System.Collections.Generic;
using GlieseOS.Drivers.Bench.Models;
using GlieseOS.Drivers.Machine;
using GlieseOS.Drivers.Power;
using GlieseOS.Drivers.Qualcomm;
using GlieseOS.Drivers.Rpm;
using GlieseOS.Drivers.Spmi;

namespace GlieseOS.Tests;

/// <summary>The voltages the kernel asks for, the crown's laser, the vibrator's chip and the WiFi chip's bus: the line to the RPM, the requests, and what the power chip says of its lines.</summary>
internal static class SupplyChecks
{
    private const uint Out = 0x1200;
    private const uint In = 0x2A00;

    public static void Run()
    {
        Asked();
        LetGoOf();
        Otherwise();
        QueuesInUse();
        OddTables();
        OddAnswers();
        RoundTheQueue();
        FullQueue();
        Lines();
        WithTheSensor();
    }

    private static void Asked()
    {
        Check.Case("The RPM turns the laser's line on");
        Rig rig = new();
        Check.Equal("28 3000", $"{rig.Supply.Line} {rig.Supply.Millivolts}", "the laser's voltage: line 28 at 3000 mV");
        Check.That(!rig.Lines.LaserIsOn, "the line is off");
        Check.Null(rig.Link.Start(), "the channel opens");
        Check.That(rig.Link.IsOpen && !rig.Lines.LaserIsOn, "and nothing is on yet");
        Check.Null(rig.Link.TurnOn(rig.Supply), "the request is taken");
        Check.Equal("line 28 at 3000000", string.Join('|', rig.Rpm.Requests), "what the RPM did");
        Check.Equal("716572 38 2 0 616F646C 1C 24 6E657773 4 1 7675 4 2DC6C0 646D736C 4 7", string.Join(' ', Array.ConvertAll(rig.Rpm.LastRequest, static word => $"{word:X}")), "the request, word for word");
        Check.That(rig.Lines.LaserIsOn, "the line is on");
        Check.Equal("rpm: reading the shared memory|rpm: queues of 400 and 400, at 0 0, 0 0|rpm: saying which version|rpm: opening rpm_requests, version said, open there|rpm: channel open, number 7 there", string.Join('|', rig.Log.Lines), "what it says on the way");
        Check.That(rig.Delay.Total < 5000, $"after {rig.Delay.Total} us");
        rig.CheckClean();
    }

    private static void LetGoOf()
    {
        Check.Case("An RPM that lets go of the lines nobody asks for");
        Check.Equal("28 3000|19 1800|17 1800", string.Join('|', Array.ConvertAll(PixelWatch3Supplies.All, static supply => $"{supply.Line} {supply.Millivolts}")), "the watch's three voltages, the WiFi's last");
        Rig rig = new();
        Pm5100Lines lines = new(new SpmiAccess(rig.Arbiter, 1));
        rig.Rpm.LetsGoOfLines = true;
        Check.Equal("line 17 on, 1800 mV (21 71, 80, 80)", lines.Describe(17), "the WiFi's bus has its voltage, as the boot firmware left it");
        Check.Null(rig.Link.Start(), "the channel opens");
        Check.Equal("line 17 off, 0 mV (21 71, 00, 00)", lines.Describe(17), "and it is gone");
        Check.Equal("line 21 on, 1800 mV (21 71, 80, 80)", lines.Describe(Pm5100Lines.KnownLine), "the one that is always on is not");
        Check.Null(rig.Link.TurnOn(rig.Supply), "the laser is asked for");
        Check.That(rig.Lines.LaserIsOn && !rig.Lines.WifiIsOn, "which does not bring it back");
        Check.Null(rig.Link.TurnOn(PixelWatch3Supplies.WifiBus), "it is asked for");
        Check.Equal("716572 38 3 0 616F646C 11 24 6E657773 4 1 7675 4 1B7740 646D736C 4 7", string.Join(' ', Array.ConvertAll(rig.Rpm.LastRequest, static word => $"{word:X}")), "the request, word for word");
        Check.That(rig.Lines.LaserIsOn && rig.Lines.WifiIsOn, "and both are on");
        rig.CheckClean();
    }

    private static void Otherwise()
    {
        Check.Case("An RPM that goes about it otherwise");
        (string What, Action<RpmModel> Set)[] ways =
        [
            ("one that opens its channel once it is asked", static rpm => rpm.WaitsToBeAsked = true),
            ("one with no other channel", static rpm => rpm.HasOtherChannels = false),
            ("one that takes its time", static rpm => rpm.LooksBeforeAnswer = 2000),
            ("one that answers at once", static rpm => rpm.LooksBeforeAnswer = 0),
            ("one that names options twice", static rpm => rpm.TimesWithOptions = 2),
            ("one that cuts its answers in two", static rpm => rpm.CutsAnswers = true),
            ("one that answers another request first", static rpm => rpm.AnswersOthersFirst = true),
            ("one that wants to be rung at", static rpm => rpm.WantsRing = true),
            ("one that spoke before it was spoken to", static rpm => rpm.Say(3 | (5u << 16), 0)),
        ];
        foreach ((string what, Action<RpmModel> set) in ways)
        {
            Rig rig = new();
            set(rig.Rpm);
            string? failure = rig.Link.Start() ?? rig.Link.TurnOn(rig.Supply);
            bool spoken = what.StartsWith("one that spoke", StringComparison.Ordinal);
            Check.That(failure is null && rig.Lines.LaserIsOn, $"{what} ({failure ?? "on"})");
            if (!spoken)
            {
                rig.CheckClean();
            }
        }
    }

    private static void QueuesInUse()
    {
        Check.Case("Queues the firmware left in use");
        foreach ((uint place, string says) in ((uint, string)[])[(Out, "40 0, 0 0"), (Out + 4, "0 40, 0 0"), (In, "0 0, 40 0")])
        {
            Rig rig = new();
            rig.Rpm[place] = 0x40;
            Check.Fails(rig.Link.Start(), $"queues in use ({says})", "nothing is said on them");
            Check.Equal(0, rig.Rpm.Rings, "times the RPM was rung at");
            Check.Equal(0x40u, rig.Rpm[place], "and they are as they were");
            Check.Fails(rig.Link.TurnOn(rig.Supply), "no channel", "nor is a request made");
            Check.Equal(0, rig.Rpm.Rings, "times the RPM was rung at");
            rig.CheckClean();
        }
    }

    private static void OddTables()
    {
        Check.Case("A shared memory that is not what it should be");
        uint table = RpmModel.TableOffset;
        (uint Place, uint Value, string Says)[] odd =
        [
            (table, 0, "no table of queues (00000000)"),
            (table + 4, 21, "table of 21 queues"),
            (table + 4, 2, "no queue from the RPM"),
            (table + 4, 0, "no queue to the RPM"),
            (table + 24, 0x3F00, "queue at 3F00"),
            (table + 24, 0xFFFFFFF8, "queue at FFFFFFF8"),
            (table + 24, 0x1202, "queue at 1202"),
            (table + 28, 0, "of 0 bytes"),
            (table + 28, 0x404, "of 404 bytes"),
            (table + 28, 0xFFFFFFF8, "of FFFFFFF8 bytes"),
        ];
        foreach ((uint place, uint value, string says) in odd)
        {
            Rig rig = new();
            rig.Rpm[place] = value;
            Check.Fails(rig.Link.Start(), says, $"{value:X} at {place:X}");
            Check.Equal(0, rig.Rpm.Rings, "times the RPM was rung at");
            rig.CheckClean();
        }
    }

    private static void OddAnswers()
    {
        Check.Case("An RPM that does not do it");
        Refused(static rpm => rpm.Silent = true, "no answer to the version");
        Refused(static rpm => rpm.VersionAsked = 0, "version 0 asked for");
        Refused(static rpm => rpm.TimesWithOptions = 100, "options 6 asked for");
        Refused(static rpm => rpm.ForgetsChannel = true, "no answer to the channel");
        Refused(static rpm => rpm.ForgetsRequests = true, "no answer to the request");
        Refused(static rpm => rpm.Fault = "resource does not exist", "refused: resource does not exist");
        Refused(static rpm => { rpm.Fault = "resource does not exist"; rpm.CutsAnswers = true; }, "refused: resource does not exist");
        Refused(static rpm => rpm.Say(0x55, 0), "message 85 not understood");
        Refused(static rpm => rpm.Say(2 | (3u << 16), 0x1000), "message 2 not understood");
        Refused(static rpm => rpm.Say(9 | (3u << 16), 0, 0xFFFFFFF0, 0), "message 9 not understood");
        Refused(static rpm => rpm[In + 4] = 0x1000, "queue from the RPM at 0 1000");
        Refused(static rpm => rpm[In + 4] = 0x0C, "queue from the RPM at 0 C");
    }

    private static void Refused(Action<RpmModel> set, string says)
    {
        Rig rig = new();
        set(rig.Rpm);
        Check.Fails(rig.Link.Start() ?? rig.Link.TurnOn(rig.Supply), says, "it stops there");
        Check.That(!rig.Lines.LaserIsOn, "the line is off");
        Check.That(rig.Delay.Total < 700000, $"after {rig.Delay.Total / 1000} ms, not a hang");
        rig.CheckClean();
    }

    private static void RoundTheQueue()
    {
        foreach (uint length in (uint[])[0x80, 0x88, 0xF8])
        {
            Check.Case($"Queues of {length:X} bytes, gone round many times");
            Rig rig = new(length);
            rig.Rpm.Fault = null;
            Check.Null(rig.Link.Start(), "the channel opens");
            int done = 0;
            for (int i = 0; i < 40; i++)
            {
                rig.Rpm.CutsAnswers = i % 3 == 0;
                done += rig.Link.TurnOn(rig.Supply) is null ? 1 : 0;
            }

            Check.Equal(40, done, "requests taken");
            Check.Equal(40, rig.Rpm.Requests.Count, "and done, each once");
            Check.Equal(41u, rig.Rpm.LastRequest[2], "the last one's number");
            rig.CheckClean();
        }
    }

    private static void FullQueue()
    {
        Check.Case("An RPM that stops reading, its queue just long enough for two requests");
        Rig rig = new(0xA0);
        Check.Null(rig.Link.Start(), "the channel opens");
        rig.Rpm.Silent = true;
        Check.Fails(rig.Link.TurnOn(rig.Supply), "no answer to the request", "the first request waits there");
        uint writer = rig.Rpm[Out + 4];
        Check.Fails(rig.Link.TurnOn(rig.Supply), "queue to the RPM full", "the second would fill it whole, which reads as empty");
        Check.Equal(writer, rig.Rpm[Out + 4], "and it is not written");
        rig.CheckClean();
    }

    private static void Lines()
    {
        Check.Case("What the power chip says of its lines");
        Rig rig = new();
        Pm5100Lines lines = new(new SpmiAccess(rig.Arbiter, 1));
        Check.Equal("line 21 on, 1800 mV (21 71, 80, 80)", lines.Describe(Pm5100Lines.KnownLine), "the one that is always on");
        Check.Equal("line 28 off, 0 mV (21 71, 00, 00)", lines.Describe(28), "the laser's, before");
        Check.Null(rig.Link.Start() ?? rig.Link.TurnOn(rig.Supply), "the RPM turns it on");
        Check.Equal("line 28 on, 3000 mV (21 71, 80, 80)", lines.Describe(28), "the laser's, after");
        Check.Equal("line 3 not read (NoPeripheral)", lines.Describe(3), "one the bus does not have");
        rig.Lines.Refusals[0x5B40] = SpmiStatus.Denied;
        Check.Equal("line 28 not read (Denied)", lines.Describe(28), "one that may not be read");
        rig.CheckClean();
    }

    private static void WithTheSensor()
    {
        Check.Case("The crown's sensor, whose laser is that line's");
        Rig rig = new();
        GlieseOS.Tests.Rig crown = GlieseOS.Tests.Rig.Started();
        crown.Crown.Supply = rig.Lines;
        Check.Null(crown.CrownSensor.Start(), "it answers with its laser off, as on the watch");
        crown.Crown.Turn(50);
        crown.CrownSensor.ReadMotion(out int counts);
        crown.CrownSensor.ReadLight(out byte light);
        Check.Equal("0 5", $"{counts} {light}", "and counts nothing, in the dark");
        Check.Null(rig.Link.Start() ?? rig.Link.TurnOn(rig.Supply), "the RPM turns the laser on");
        Check.Null(crown.CrownSensor.Start(), "the sensor starts");
        crown.Crown.Turn(50);
        crown.CrownSensor.ReadMotion(out counts);
        crown.CrownSensor.ReadLight(out light);
        Check.Equal("50 72", $"{counts} {light}", "and counts");
        rig.CheckClean();
    }

    /// <summary>The RPM and the power chip as models, and the kernel's classes over them.</summary>
    private sealed class Rig
    {
        private readonly BenchLedger _ledger = new();

        public Rig(uint queueBytes = 0x400)
        {
            Lines = new PowerLinesModel(_ledger);
            Rpm = new RpmModel(_ledger, Lines, PixelWatch3Supplies.All, queueBytes);
            Link = new RpmLink(Rpm.Open(RpmLink.MemoryResource), Rpm.Open(RpmLink.DoorbellResource), Delay, Log);
            SpmiArbiterModel model = new(_ledger, new PowerChipModel(_ledger), environment: 0, Lines);
            Arbiter = new SpmiArbiter(model.Open(SpmiArbiter.CoreResource), model.Open(SpmiArbiter.ChannelsResource), model.Open(SpmiArbiter.ConfigurationResource), 0, Delay, new ListLog());
            Arbiter.Start();
        }

        public PowerLinesModel Lines { get; }

        public RpmModel Rpm { get; }

        public RpmLink Link { get; }

        public SpmiArbiter Arbiter { get; }

        public RpmSupply Supply { get; } = PixelWatch3Supplies.CrownLaser;

        public FakeDelay Delay { get; } = new();

        public ListLog Log { get; } = new();

        public void CheckClean()
        {
            List<string> violations = _ledger.Violations;
            Check.That(violations.Count == 0, violations.Count == 0 ? "nothing the RPM would not forgive" : $"refused: {violations[0]}");
        }
    }
}
