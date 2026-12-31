using System;
using GlieseOS.Drivers.I2c;
using GlieseOS.Drivers.Qualcomm;
using GlieseOS.Drivers.Touch;

namespace GlieseOS.Tests;

/// <summary>
/// The drivers of the touchscreen, of the crown's sensor, of its laser's voltage and of the vibrator, and the reason of a restart, against a model of the watch's hardware. The model was written
/// from the same documents as the drivers: a pass says the drivers hold together and do none
/// of the things that stop the watch, not that the watch answers as the model does.
/// </summary>
internal static class Program
{
    private const uint NoAcknowledgeBit = 1u << 10;
    private const uint BusProtocolBit = 1u << 12;
    private const uint ArbitrationLostBit = 1u << 13;
    private const uint CommandFailureBit = 1u << 3;

    private static int Main()
    {
        BusFromFirmwareState();
        BusFromNothing();
        ClocksThatDoNotStart();
        ClockGenerator();
        EnginesRefused();
        Pins();
        ControllerFound();
        ControllerNotFound();
        Reports();
        Transfers();
        Faults();
        Timeouts();
        CrownChecks.Run();
        SupplyChecks.Run();
        VibratorChecks.Run();
        RestartChecks.Run();
        MemoryChecks.Run();

        Console.WriteLine();
        Console.WriteLine($"{Check.Passed} passed, {Check.Failed} failed");
        return Check.Failed == 0 ? 0 : 1;
    }

    private static void BusFromFirmwareState()
    {
        Check.Case("The bus comes up from what the firmware leaves");
        Rig rig = new();
        Check.Null(rig.Bus.Start(), "the bus starts");
        Check.Equal(0xBC0u, rig.Clocks.VoteValue, "the wrapper's four clocks and engine 1's are voted for");
        Check.That(rig.Log.Mentions("clk: votes C0 > BC0"), "the log says what the votes were and are");
        Check.Equal("clk: reading the votes", rig.Log.Lines[0], "the first stage names the clock controller");
        Check.That(rig.Pins.IsBusLine(Rig.DataPin, Rig.PinFunction) && rig.Pins.IsBusLine(Rig.ClockPin, Rig.PinFunction), "pins 10 and 11 are the engine's, pulled up");
        Check.That(!rig.Engine.RaisesInterrupts, "the engine raises no interrupt, which nothing would handle");
        Check.Equal(I2cStatus.Done, rig.Bus.Master.Transfer(Rig.PatternAddress, [0x10], Span<byte>.Empty), "a first write goes through");
        Check.Equal(400000u, rig.Engine.LastBusHertz, "the bus runs at 400 kHz");
        rig.CheckClean();

        Check.Case("Votes found in the register are kept");
        rig = new Rig(vote: 0x40C1);
        Check.Null(rig.Bus.Start(), "the bus starts");
        Check.Equal(0x4BC1u, rig.Clocks.VoteValue, "the votes of others are still there");
        rig.CheckClean();

        Check.Case("The clocks as a watch's firmware left them: all voted for, the slave bus clock gated by the hardware");
        rig = new Rig(vote: Rig.WatchVote);
        rig.Clocks.SlaveBusGated = true;
        Check.Null(rig.Bus.Start(), "the bus starts");
        Check.Equal(Rig.WatchVote, rig.Clocks.VoteValue, "the votes are as they were");
        Check.That(rig.Log.Mentions("clk: votes 10BE0 > 10BE0"), "the log says the votes");
        Check.That(rig.Log.Mentions("clk: bus 0 8000000A"), "the log says what the two bus clocks read");
        Check.Null(rig.Chip.Start(), "the controller is found");
        rig.CheckClean();

        Check.Case("Both bus clocks gated by the hardware, nothing voted for");
        rig = new Rig(vote: 0);
        rig.Clocks.MasterBusGated = true;
        rig.Clocks.SlaveBusGated = true;
        Check.Null(rig.Bus.Start(), "the bus starts");
        Check.Equal(I2cStatus.Done, rig.Bus.Master.Transfer(Rig.PatternAddress, [0x10], Span<byte>.Empty), "a write goes through");
        rig.CheckClean();
    }

    private static void BusFromNothing()
    {
        Check.Case("The bus comes up with every clock off");
        Rig rig = new(vote: 0);
        Check.Null(rig.Bus.Start(), "the bus starts");
        Check.Null(rig.Chip.Start(), "the controller is found");
        rig.CheckClean();
    }

    private static void ClocksThatDoNotStart()
    {
        Check.Case("The vote register does not keep the votes");
        Rig deaf = new();
        deaf.Clocks.IgnoresVotes = true;
        Check.Fails(deaf.Bus.Start(), "votes did not take (C0)", "the start stops there");
        Check.Equal(0, deaf.Engine.Accesses, "registers of the engine touched");
        deaf.CheckClean();

        Check.Case("The wrapper's bus clocks do not start");
        Rig rig = new(vote: 0);
        rig.Clocks.BusClocksNeverStart = true;
        Check.Fails(rig.Bus.Start(), "bus clocks off", "the start stops there");
        Check.Equal(0, rig.Engine.Accesses, "registers of the engine touched");
        rig.CheckClean();

        Check.Case("Engine 1's clock does not start");
        rig = new Rig(vote: 0);
        rig.Clocks.EngineClockNeverStarts = true;
        Check.Fails(rig.Bus.Start(), "engine clock off", "the start stops there");
        Check.Equal(0, rig.Engine.Accesses, "registers of the engine touched");
        rig.CheckClean();

        Check.Case("The wrapper's core clocks stay off: the engine reads and is deaf");
        rig = new Rig();
        rig.Clocks.CoreClocksNeverStart = true;
        Check.Null(rig.Bus.Start(), "the bus starts, the engine's registers read");
        Check.That(rig.Log.Mentions("clk: core off"), "the log says the core clocks are off");
        Check.Fails(rig.Chip.Start(), "Timeout", "the controller is not found");
        Check.That(rig.Delay.Total < 200000, $"after {rig.Delay.Total / 1000} ms of waiting, not a hang");
        Check.That(rig.Ledger.Violations.Count == 0, "nothing the watch would not forgive");
    }

    private static void ClockGenerator()
    {
        Check.Case("Engine 1's clock generator is on another source");
        Rig rig = new(generatorConfig: 0x103);
        Check.Null(rig.Bus.Start(), "the bus starts");
        Check.Equal(0u, rig.Clocks.ConfigValue, "the generator is back on the crystal, undivided");
        Check.Equal(I2cStatus.Done, rig.Bus.Master.Transfer(Rig.PatternAddress, [0x10], Span<byte>.Empty), "a write goes through");
        Check.Equal(400000u, rig.Engine.LastBusHertz, "the bus runs at 400 kHz");
        rig.CheckClean();

        Check.Case("The engine picks its clock's frequency itself");
        rig = new Rig(generatorConfig: 0x103);
        rig.Clocks.LevelsValue = 1;
        Check.Null(rig.Bus.Start(), "the bus starts");
        Check.Equal(0x103u, rig.Clocks.ConfigValue, "the generator is left as it is");
        Check.Equal(I2cStatus.Done, rig.Bus.Master.Transfer(Rig.PatternAddress, [0x10], Span<byte>.Empty), "a write goes through");
        Check.Equal(400000u, rig.Engine.LastBusHertz, "the bus runs at 400 kHz");
        rig.CheckClean();

        Check.Case("The generator does not take the crystal");
        rig = new Rig(generatorConfig: 0x103);
        rig.Clocks.GeneratorNeverSettles = true;
        Check.Fails(rig.Bus.Start(), "clock generator", "the start stops there");
        Check.Equal(0, rig.Engine.Accesses, "registers of the engine touched");
        rig.CheckClean();
    }

    private static void EnginesRefused()
    {
        Check.Case("An engine that is not what the driver is for");
        Rig rig = new();
        rig.Engine.Protocol = 2;
        Check.Fails(rig.Bus.Start(), "protocol 2", "an engine set up for another protocol");
        rig.CheckClean();

        rig = new Rig();
        rig.Engine.FifoInterfaceDisabled = true;
        Check.Fails(rig.Bus.Start(), "no FIFO interface", "an engine without a FIFO interface");
        rig.CheckClean();

        rig = new Rig();
        rig.Engine.FifoDepth = 0;
        Check.Fails(rig.Bus.Start(), "FIFO depth", "an engine whose FIFO depth does not read");
        rig.CheckClean();

        rig = new Rig();
        Check.Equal(I2cStatus.ControllerError, rig.Bus.Master.Transfer(Nt38350.FirmwareAddress, [0], Span<byte>.Empty), "a transfer before the start is refused");
        Check.Equal(0, rig.Engine.Accesses, "registers of the engine touched");
    }

    private static void Pins()
    {
        Check.Case("Pins as the firmware could leave them");
        Rig rig = new();

        // A pin the sensor island can own, on another function, driven hard as an output.
        rig.Pins[Rig.DataPin] = 0xBCC;
        Check.Null(rig.Bus.Start(), "the bus starts");
        Check.Equal(0x1807u, rig.Pins[Rig.DataPin], "pin 10: function 1, pull-up, 2 mA, no output, given to the processor");
        Check.Equal(0x7u, rig.Pins[Rig.ClockPin], "pin 11: function 1, pull-up, 2 mA");
        Check.That(rig.Log.Mentions("pins: 10 BCC > 1807, 11 1 > 7"), "the log says what the pins were and are");
        rig.CheckClean();

        Sw5100Pins pins = new(rig.Pins);
        Check.That(Throws(() => pins.UseFunction(9, 1, PinPull.Up)), "pin 9, the secure world's, is refused");
        Check.That(Throws(() => pins.Control(3)), "pin 3 is not read either");
        Check.That(Throws(() => pins.UseFunction(112, 1, PinPull.Up)), "pin 112 does not exist");
        Check.That(rig.Ledger.Violations.Count == 0, "and none of them reached the pin controller");
    }

    private static void ControllerFound()
    {
        Check.Case("The controller answers");
        Rig rig = new();
        Check.Null(rig.Bus.Start(), "the bus starts");
        Check.Null(rig.Chip.Start(), "the controller is found");
        Check.Equal((byte)4, rig.Chip.FirmwareVersion, "firmware version");
        Check.Equal(408, rig.Chip.MaxX, "largest X");
        Check.Equal(408, rig.Chip.MaxY, "largest Y");
        Check.That(!rig.Chip.WasRestarted && rig.Touch.Restarts == 0, "the firmware was not restarted");
        Check.Equal("W 01: FF0200 | W 01: 78 | R 01: 8", string.Join(" | ", rig.Touch.Transfers), "what went on the bus");
        rig.CheckClean();

        Check.Case("Another panel's ranges");
        rig = new Rig();
        rig.Touch.FirmwareVersion = 7;
        rig.Touch.MaxX = 416;
        rig.Touch.MaxY = 450;
        Check.Null(rig.Bus.Start(), "the bus starts");
        Check.Null(rig.Chip.Start(), "the controller is found");
        Check.Equal((byte)7, rig.Chip.FirmwareVersion, "firmware version");
        Check.Equal(416, rig.Chip.MaxX, "largest X");
        Check.Equal(450, rig.Chip.MaxY, "largest Y");
        rig.CheckClean();

        Check.Case("The firmware says nothing until it is restarted");
        rig = new Rig();
        rig.Touch.SilentUntilRestart = true;
        Check.Null(rig.Bus.Start(), "the bus starts");
        Check.Null(rig.Chip.Start(), "the controller is found");
        Check.That(rig.Chip.WasRestarted && rig.Touch.Restarts == 1, "the firmware was restarted, once");
        Check.That(rig.Touch.Transfers.Contains("W 62: 0069"), "by the chip's own address");
        Check.That(rig.Delay.Total >= 35000, $"and given its time ({rig.Delay.Total / 1000} ms)");
        Check.Equal(408, rig.Chip.MaxX, "largest X");
        rig.CheckClean();
    }

    private static void ControllerNotFound()
    {
        Check.Case("Nothing at the controller's addresses");
        Rig rig = new();
        rig.Touch.Absent = true;
        Check.Null(rig.Bus.Start(), "the bus starts");
        Check.Fails(rig.Chip.Start(), "NoAcknowledge at 62, NoAcknowledge at 01", "the controller is not found");
        Check.Equal(I2cStatus.Done, rig.Bus.Master.Transfer(Rig.PatternAddress, [0x10], Span<byte>.Empty), "the bus still serves its other device");
        rig.CheckClean();

        Check.Case("The firmware does not come back from a restart");
        rig = new Rig();
        rig.Touch.SilentUntilRestart = true;
        rig.Touch.StuckAfterRestart = true;
        Check.Null(rig.Bus.Start(), "the bus starts");
        Check.Fails(rig.Chip.Start(), "did not come back", "the controller is not found");
        Check.That(rig.Delay.Total < 2000000, $"after {rig.Delay.Total / 1000} ms of waiting, not a hang");
        rig.CheckClean();
    }

    private static void Reports()
    {
        Check.Case("Reports");
        Rig rig = Rig.Started();
        int starts = rig.Engine.RepeatedStarts;
        Check.Equal(I2cStatus.Done, rig.Chip.ReadReport(out TouchReport report), "a report reads");
        Check.That(report.Kind == TouchReportKind.Fingers && report.Fingers == 0 && !report.Down, "nothing on the panel");
        Check.Equal("W 01: 00 | R 01: 17", string.Join(" | ", rig.Touch.Transfers), "what went on the bus");
        Check.Equal(starts + 1, rig.Engine.RepeatedStarts, "the read follows the write after a repeated start");

        (int X, int Y)[] places = [(0, 0), (408, 408), (1, 407), (200, 100), (255, 256), (15, 240), (408, 0)];
        foreach ((int x, int y) in places)
        {
            rig.Touch.Clear();
            rig.Touch.Touch(1, x, y, moving: false);
            rig.Chip.ReadReport(out report);
            Check.That(report.Down && report.Fingers == 1 && report.X == x && report.Y == y, $"a finger at {x},{y} reads {report.X},{report.Y}");
        }

        rig.Touch.Touch(1, 50, 60, moving: true);
        rig.Chip.ReadReport(out report);
        Check.That(report.Down && report.X == 50 && report.Y == 60, "a finger that moved reads where it is");

        rig.Touch.Lift(1);
        rig.Chip.ReadReport(out report);
        Check.That(!report.Down && report.Fingers == 0, "a finger that left is not down");

        rig.Touch.Clear();
        rig.Touch.Touch(2, 300, 20, moving: false);
        rig.Chip.ReadReport(out report);
        Check.That(report.Down && report.Fingers == 1 && report.X == 300 && report.Y == 20, "the second finger alone is the pointer");

        rig.Touch.Touch(1, 10, 20, moving: false);
        rig.Chip.ReadReport(out report);
        Check.That(report.Down && report.Fingers == 2 && report.X == 10 && report.Y == 20, "with two fingers, the first is the pointer");

        rig.Touch.Clear();
        rig.Touch.Touch(1, 500, 100, moving: false);
        rig.Chip.ReadReport(out report);
        Check.That(!report.Down, "a position outside the panel's range is no finger");

        rig.Touch.Function(1, 15);
        rig.Chip.ReadReport(out report);
        Check.That(report.Kind == TouchReportKind.Function && report.Function == 1 && report.Code == 15 && !report.Down, "a function page with a tap gesture is no finger");

        rig.Touch.Function(4, 0);
        rig.Chip.ReadReport(out report);
        Check.That(report.Kind == TouchReportKind.Function && report.Function == 4 && !report.Down, "a palm is no finger");

        rig.Touch.Gesture(15);
        rig.Chip.ReadReport(out report);
        Check.That(report.Kind == TouchReportKind.Function && report.Function == 1 && report.Code == 15 && !report.Down, "a gesture named in a finger's place is no finger");

        rig.Touch.Clear();
        rig.Touch.Touch(1, 5, 6, moving: false);
        rig.Touch.RestartByItself();
        rig.Chip.ReadReport(out report);
        Check.That(report.Kind == TouchReportKind.FirmwareRestarted && !report.Down, "the pattern of a firmware that restarted is no finger");
        rig.Chip.ReadReport(out report);
        Check.That(report.Down && report.X == 5 && report.Y == 6, "and the report after it reads again");

        rig.Engine.FaultOnNextRead = NoAcknowledgeBit;
        Check.Equal(I2cStatus.NoAcknowledge, rig.Chip.ReadReport(out report), "a report whose read is refused says so");
        Check.That(!report.Down, "and holds no finger");
        Check.Equal(I2cStatus.Done, rig.Chip.ReadReport(out report), "the report after it reads");
        rig.CheckClean();
    }

    private static void Transfers()
    {
        uint[] depths = [2, 8, 16, 64];
        int[] lengths = [1, 2, 3, 4, 5, 17, 59, 60, 61, 64, 100];
        int[] chunks = [0, 1, 3];
        foreach (uint depth in depths)
        {
            Check.Case($"Transfers of every length, FIFO of {depth} words");
            Rig rig = new();
            rig.Engine.FifoDepth = depth;
            Check.Null(rig.Bus.Start(), "the bus starts");
            GeniI2cMaster bus = rig.Bus.Master;

            bool writes = true;
            foreach (int length in lengths)
            {
                byte[] data = new byte[length];
                for (int i = 0; i < length; i++)
                {
                    data[i] = (byte)(0xA0 + (i * 3));
                }

                writes &= bus.Transfer(Rig.PatternAddress, data, Span<byte>.Empty) == I2cStatus.Done;
                writes &= rig.Pattern.Writes.Count > 0 && rig.Pattern.Writes[^1].AsSpan().SequenceEqual(data);
            }

            Check.That(writes, $"writes of {string.Join(", ", lengths)} bytes arrive whole and in order");

            foreach (int chunk in chunks)
            {
                rig.Engine.RxChunkWords = chunk;
                bool reads = true;
                foreach (int length in lengths)
                {
                    byte[] data = new byte[length];
                    reads &= bus.Transfer(Rig.PatternAddress, ReadOnlySpan<byte>.Empty, data) == I2cStatus.Done;
                    for (int i = 0; i < length; i++)
                    {
                        reads &= data[i] == PatternSlave.At(i);
                    }
                }

                string pace = chunk == 0 ? "all at once" : $"{chunk} at a time";
                Check.That(reads, $"reads of the same lengths, the words landing {pace}");
            }

            int starts = rig.Engine.RepeatedStarts;
            byte[] answer = new byte[9];
            Check.Equal(I2cStatus.Done, bus.Transfer(Rig.PatternAddress, [0xAA, 0xBB], answer), "a write then a read");
            bool whole = rig.Pattern.Writes[^1].AsSpan().SequenceEqual((ReadOnlySpan<byte>)[0xAA, 0xBB]);
            for (int i = 0; i < answer.Length; i++)
            {
                whole &= answer[i] == PatternSlave.At(i);
            }

            Check.That(whole && rig.Engine.RepeatedStarts == starts + 1, "both whole, with one repeated start between them");
            Check.Equal(0, bus.Failures, "transfers that failed");
            rig.CheckClean();
        }
    }

    private static void Faults()
    {
        Check.Case("What goes wrong on the bus");
        Rig rig = Rig.Started();
        GeniI2cMaster bus = rig.Bus.Master;
        byte[] read = new byte[4];

        Check.Equal(I2cStatus.NoAcknowledge, bus.Transfer(0x30, [1], Span<byte>.Empty), "a write to an address nothing answers at");
        Check.That((bus.LastFault & NoAcknowledgeBit) != 0, $"the engine's status is kept (0x{bus.LastFault:X})");
        Check.Equal(I2cStatus.Done, bus.Transfer(Rig.PatternAddress, [1], read), "the transfer after it goes through");

        Check.Equal(I2cStatus.NoAcknowledge, bus.Transfer(0x30, ReadOnlySpan<byte>.Empty, read), "a read from that address");
        Check.Equal(I2cStatus.Done, bus.Transfer(Rig.PatternAddress, [1], read), "the transfer after it goes through");

        rig.Engine.FaultOnNextCommand = ArbitrationLostBit;
        Check.Equal(I2cStatus.ArbitrationLost, bus.Transfer(Rig.PatternAddress, [1], read), "the bus lost to another master");
        rig.Engine.FaultOnNextCommand = BusProtocolBit;
        Check.Equal(I2cStatus.BusError, bus.Transfer(Rig.PatternAddress, [1], read), "a start the engine did not send");
        rig.Engine.FaultOnNextCommand = CommandFailureBit;
        Check.Equal(I2cStatus.ControllerError, bus.Transfer(Rig.PatternAddress, [1], read), "a command the engine ends short");

        rig.Engine.FaultOnNextRead = NoAcknowledgeBit;
        Check.Equal(I2cStatus.NoAcknowledge, bus.Transfer(Rig.PatternAddress, [1], read), "a read refused after its write was taken");
        Check.That(!rig.Engine.BusHeld, "the bus kept for that read is released");

        int writes = rig.Pattern.Writes.Count;
        rig.Engine.RefuseNextWrite = true;
        Check.Equal(I2cStatus.NoAcknowledge, bus.Transfer(Rig.PatternAddress, [1, 2, 3], Span<byte>.Empty), "a write whose last byte the device refuses");
        Check.Equal(writes, rig.Pattern.Writes.Count, "writes the device took meanwhile");

        Check.Equal(I2cStatus.Done, bus.Transfer(Rig.PatternAddress, [1], read), "the transfer after all that goes through");
        Check.Equal(7, bus.Failures, "transfers counted as failed");
        Check.That(rig.Engine.Cancelled == 0 && rig.Engine.Aborted == 0, "no command had to be cancelled: each had ended by itself");
        rig.CheckClean();
    }

    private static void Timeouts()
    {
        Check.Case("A command that never ends");
        Rig rig = Rig.Started();
        GeniI2cMaster bus = rig.Bus.Master;
        byte[] read = new byte[4];

        rig.Engine.CommandsNeverEnd = true;
        ulong before = rig.Delay.Total;
        Check.Equal(I2cStatus.Timeout, bus.Transfer(Rig.PatternAddress, [1], Span<byte>.Empty), "a write the engine never ends");
        ulong took = rig.Delay.Total - before;
        Check.That(took >= 20000 && took <= 45000, $"given up after {took / 1000} ms");
        Check.Equal(0u, bus.LastFault, "the engine said nothing");

        before = rig.Delay.Total;
        Check.Equal(I2cStatus.Timeout, bus.Transfer(Rig.PatternAddress, ReadOnlySpan<byte>.Empty, read), "a read the engine never ends");
        took = rig.Delay.Total - before;
        Check.That(took >= 20000 && took <= 45000, $"given up after {took / 1000} ms");

        rig.Engine.CommandsNeverEnd = false;
        Check.That(rig.Engine.Cancelled == 2 && rig.Engine.Aborted == 0, "both were cancelled, neither aborted");
        Check.Equal(I2cStatus.Done, bus.Transfer(Rig.PatternAddress, [1], read), "the transfer after them goes through");

        rig.Engine.CommandsNeverEnd = true;
        rig.Engine.IgnoresCancel = true;
        Check.Equal(I2cStatus.Timeout, bus.Transfer(Rig.PatternAddress, [1], Span<byte>.Empty), "a command that does not take a cancellation either");
        rig.Engine.CommandsNeverEnd = false;
        Check.That(rig.Engine.Cancelled == 2 && rig.Engine.Aborted == 1, "it was aborted");
        Check.Equal(I2cStatus.Done, bus.Transfer(Rig.PatternAddress, [1], read), "the transfer after it goes through");
        rig.CheckClean();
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
