using System;
using System.Globalization;
using System.IO;
using System.Linq;
using GlieseOS.Drivers.Bluetooth;
using GlieseOS.Drivers.Bluetooth.Link;
using GlieseOS.Drivers.Qualcomm;

namespace GlieseOS.Tests;

/// <summary>
/// The drivers of the watch's Bluetooth chip and of its serial line against a model of their
/// hardware. The model was written from the same documents as the drivers: a pass says the
/// drivers hold together and do none of the things that stop the watch, not that the watch
/// answers as the model does.
/// </summary>
internal static class Program
{
    private static int Main(string[] arguments)
    {
        if (arguments is ["link", string port, ..])
        {
            return LinkRun.Run(int.Parse(port, CultureInfo.InvariantCulture), arguments.Length > 2 ? arguments[2] : null);
        }

        Directory.SetCurrentDirectory(AppContext.BaseDirectory);
        CryptoChecks.Run();
        SessionChecks.Run();
        AttributeChecks.Run();
        LinkChecks.Run();
        SwitchChecks.Run();
        TrustChecks.Run();
        NotificationChecks.Run();
        Speeds();
        LineAlone();
        LineRefused();
        LineCarriesBytes();
        ChipAnswers();
        ChipSlowToAnswer();
        ChipSilent();
        Firmware();
        FirmwareRefused();
        if (arguments.Length > 0)
        {
            RealFirmware(arguments[0]);
        }

        Console.WriteLine();
        Console.WriteLine($"{Check.Passed} passed, {Check.Failed} failed");
        return Check.Failed == 0 ? 0 : 1;
    }

    private static void Speeds()
    {
        foreach (bool table in new[] { false, true })
        {
            Check.Case(table ? "The clocks of an engine that picks one from its table" : "The clocks of an engine whose generator is set by the driver");
            BluetoothRig rig = new();
            GiveTable(rig, table);
            Check.Null(rig.Line.Start(), "the line starts");
            foreach (uint speed in new uint[] { 115200, 1000000, 1500000, 2000000, 3000000 })
            {
                Check.That(rig.Line.CanRun(speed), $"{speed} bits a second can be run");
                Check.Null(rig.Line.Open(speed), $"it opens at {speed}");
                double error = Math.Abs((rig.Uart.Speed / speed) - 1);
                Check.That(error < 0.001, $"and runs at {rig.Uart.Speed:F0}");
            }

            Check.That(!rig.Line.CanRun(6000000), "6000000 is refused: its clock asks for more voltage");
            Check.That(!rig.Line.CanRun(1), "and 1, which no divider reaches");
            rig.CheckClean();
        }

        Check.Case("An older engine, which looks 32 times a bit");
        BluetoothRig older = new();
        older.Uart.Samples = 32;
        Check.Null(older.Line.Start(), "the line starts");
        Check.Equal(32u, older.Line.Samples, "the time of its own talk told");
        Check.Null(older.Line.Open(2000000), "it opens at 2000000");
        Check.That(Math.Abs((older.Uart.Speed / 2000000) - 1) < 0.001, "and runs at it");
        Check.That(!older.Line.CanRun(3000000), "3000000 asks for more voltage");
        older.CheckClean();

        Check.Case("The same, with a faster clock in its table than its voltage allows");
        older = new BluetoothRig();
        GiveTable(older, true);
        older.Uart.Samples = 32;
        older.Clocks.Table[7] = (0x2201, 8, 0xFFFF - 17);
        Check.Null(older.Line.Start(), "the line starts");
        Check.That(older.Log.Mentions("64000 96000"), "the log says the 96 MHz of the table");
        Check.That(!older.Line.CanRun(3000000), "3000000, which that clock would give, is refused");
        older.CheckClean();
    }

    private static void LineAlone()
    {
        Check.Case("The line comes up from what the firmware leaves, and hears itself");
        BluetoothRig rig = new();
        Check.Null(rig.Line.Start(), "the line starts");
        Check.Equal(0x18BE0u, rig.Clocks.VoteValue & 0x18BE0u, "engine 5's clock is voted for, the votes of others kept");
        Check.Equal(BluetoothRig.OtherPllVotes | 1, rig.Clocks.PllVoteValue, "the first PLL is voted for, the votes for others kept");
        Check.Equal("clk: reading the votes", rig.Log.Lines[0], "the first stage names the clock controller");
        Check.Equal(72, rig.Line.HeardRight, "every byte is heard right");
        Check.That(rig.Line.MeasuredSpeed is > 112000 and < 118000, $"its speed is measured: {rig.Line.MeasuredSpeed}");
        Check.That(!rig.Uart.RaisesInterrupts, "it raises no interrupt, which nothing would handle");
        Check.That(!rig.Uart.SaysReady || !rig.Pins.HasFunction(BluetoothRig.ReadyPin, 1), "nobody is told it is ready");
        Check.Equal(0, rig.Peer.TurnedOn, "the chip is not turned on");
        Check.Equal(0u, rig.Line.BitsPerSecond, "and the line is not open");
        rig.CheckClean();

        Check.Case("An engine the boot firmware left listening");
        rig = new BluetoothRig();
        rig.Uart.Listening = true;
        Check.Null(rig.Line.Start(), "the line starts");
        rig.CheckClean();

        Check.Case("The same, with an engine that takes no cancellation");
        rig = new BluetoothRig();
        rig.Uart.Listening = true;
        rig.Uart.IgnoresCancel = true;
        Check.Null(rig.Line.Start(), "the line starts");
        Check.That(rig.Uart.Aborted >= 1, "what it did was aborted");
        rig.CheckClean();

        Check.Case("A processor that is held up while the line is timed");
        foreach (uint[] delays in new uint[][] { [900], [5000, 900], [40000, 40000] })
        {
            rig = new BluetoothRig();
            Array.ForEach(delays, rig.HeldUp.Enqueue);
            Check.Null(rig.Line.Start(), $"by {string.Join(" then ", delays)} us: the line starts");
            Check.That(rig.Line is { Samples: 16, MeasuredSpeed: > 112000 and < 118000 }, "at the speed of a talk that was not");
            rig.CheckClean();
        }

        rig = new BluetoothRig();
        Array.ForEach([900u, 900u, 900u], rig.HeldUp.Enqueue);
        Check.Fails(rig.Line.Start(), "bits a second, not 115200", "held up each time, it does not");

        rig = new BluetoothRig();
        Array.ForEach([900u, 900u, 40000u], rig.HeldUp.Enqueue);
        Check.Fails(rig.Line.Start(), "line at 10", "it says the best speed it saw");
        Check.Equal(16u, rig.Line.Samples, "and does not take the engine for an older one");

        Check.Case("An engine that sends and does not hear itself");
        rig = new BluetoothRig();
        rig.Uart.DoesNotHearItself = true;
        Check.Null(rig.Line.Start(), "the line starts all the same");
        Check.That(rig.Log.Mentions("uart: 0 right of 72"), "and the log says so");
        rig.CheckClean();
    }

    private static void LineRefused()
    {
        Check.Case("Lines that cannot start");
        Refused(static rig => rig.Clocks.IgnoresVotes = true, "votes did not take", "votes that do not take");
        Refused(static rig => rig.Clocks.EngineClockNeverStarts = true, "engine clock off", "a clock that does not start");
        Refused(static rig => rig.Clocks.PllNeverLocks = true, "PLL not locked", "a PLL that does not lock");
        Refused(static rig => rig.Clocks.GeneratorNeverSettles = true, "generator stuck", "a generator that does not take its setting");
        Refused(static rig => rig.Uart.Protocol = 3, "engine protocol 3, not UART", "an engine set up for I2C");
        Refused(static rig => rig.Uart.Protocol = 0, "engine protocol 0, not UART", "an engine with no firmware");
        Refused(static rig => rig.Uart.FifoInterfaceDisabled = true, "no FIFO interface", "an engine without FIFO");
        Refused(static rig => rig.Uart.FifoDepth = 0, "FIFO depths read 0", "a FIFO of no words");
        Refused(static rig => rig.Uart.NeverSends = true, "does not send", "an engine that does not send");
        Refused(static rig => rig.Uart.ClockIsOffBy = 1.3, "bits a second, not 115200", "a clock that is not what it is taken for");
        Refused(static rig => rig.Uart.ClockIsOffBy = 0.8, "bits a second, not 115200", "one too slow");
    }

    private static void Refused(Action<BluetoothRig> set, string mentions, string what)
    {
        BluetoothRig rig = new();
        set(rig);
        Check.Fails(rig.Line.Start(), mentions, what);
        Check.Equal(0, rig.Peer.TurnedOn, "the chip is not turned on");
        rig.CheckClean();
    }

    private static void LineCarriesBytes()
    {
        Check.Case("What comes while nobody reads");
        BluetoothRig rig = Started();
        Check.Null(rig.Chip.Start(), "the chip answers");

        // The name is 255 bytes: more than the FIFO holds. The line is left alone while it comes.
        Check.That(rig.Line.Write([0x01, 0x14, 0x0C, 0x00]), "its name is asked");
        rig.Delay.Wait(100000);
        byte[] into = new byte[1000];
        int got = 0;
        for (int i = 0; i < 2000 && got < 255; i++)
        {
            got += rig.Line.Read(into.AsSpan(got));
            rig.Delay.Wait(500);
        }

        Check.Equal(255, got, "the whole answer is read after a pause");
        Check.That(into[0] == 4 && into[1] == 0x0E && into[2] == 252 && into[7] == (byte)'m', "in its order");
        Check.Equal(0, rig.Uart.Overruns, "the chip was told to stop: nothing was lost");
        rig.CheckClean();
    }

    private static void ChipAnswers()
    {
        foreach (bool table in new[] { false, true })
        {
            Check.Case($"The chip is turned on and says what it is{(table ? ", the engine picking its clock" : string.Empty)}");
            BluetoothRig rig = Started(table);
            Check.Null(rig.Chip.Start(), "the chip answers");
            Check.Equal(1, rig.Peer.TurnedOn, "it was turned on once");
            Check.Equal(1, rig.Chip.AnsweredTry, "its first question was answered");
            Check.That(!rig.Peer.StartedWithReadyHost, "it started with nobody ready, as a chip that keeps its own program does");
            Check.Equal(new BluetoothVersion(0x0C, 0, 0x6119, 15), rig.Chip.VersionAtStart, "its version");
            Check.Equal("model", rig.Chip.NameAtStart, "its name");
            Check.Equal(0, rig.Peer.Garbled, "nothing reached it at a wrong speed");
            Check.Equal(0, rig.Chip.Port.Noise, "nothing came that is no packet");
            foreach (uint pin in new[] { BluetoothRig.ClearToSendPin, BluetoothRig.ReadyPin, BluetoothRig.SendPin, BluetoothRig.ReceivePin })
            {
                Check.That(rig.Pins.HasFunction(pin, 1), $"pin {pin} is the engine's");
            }

            foreach (uint pin in new[] { BluetoothRig.PowerPin, BluetoothRig.WakePin, BluetoothRig.HostWakePin })
            {
                Check.Equal("bt: reading the pins", rig.Touches[pin], $"pin {pin} was named before it was touched");
            }

            foreach (uint pin in new[] { BluetoothRig.ClearToSendPin, BluetoothRig.ReadyPin, BluetoothRig.SendPin, BluetoothRig.ReceivePin })
            {
                Check.Equal("bt: turning the chip off", rig.Touches[pin], $"so was pin {pin}");
            }

            Check.That(rig.Log.Lines.All(static line => line.Length <= 60), "no stage is longer than the panel is wide by much");
            rig.CheckClean();
        }
    }

    private static void ChipSlowToAnswer()
    {
        Check.Case("A chip that does not answer its first question");
        BluetoothRig rig = Started();
        rig.Peer.LosesResets = 1;
        Check.Null(rig.Chip.Start(), "the chip answers");
        Check.Equal(2, rig.Chip.AnsweredTry, "asked again");
        Check.Equal(1, rig.Peer.TurnedOn, "without being turned off");
        rig.CheckClean();

        Check.Case("A chip that waits for a host that is ready as it starts");
        rig = Started();
        rig.Peer.WaitsForReadyHost = true;
        Check.Null(rig.Chip.Start(), "the chip answers");
        Check.Equal(3, rig.Chip.AnsweredTry, "on the third try");
        Check.Equal(2, rig.Peer.TurnedOn, "turned off and on");
        Check.That(rig.Peer.StartedWithReadyHost, "with the line open before");
        rig.CheckClean();

        Check.Case("A chip that says bytes that are no packet as it starts, and an event nobody asked for");
        rig = Started();
        rig.Peer.SaysAsItStarts = [0x00, 0xFF, 0x33];
        rig.Peer.EventBeforeAnswer = [0x04, 0xFF, 0x03, 0x01, 0x04, 0x0E];
        Check.Null(rig.Chip.Start(), "the chip answers");
        Check.Equal(3, rig.Chip.Port.Noise, "the bytes are counted");
        Check.Equal(1, rig.Chip.Port.OtherEvents, "and the event");
        Check.Equal((byte)0xFF, rig.Chip.Port.LastOtherEvent, "with its number");
        rig.CheckClean();

        Check.Case("A chip that says another command is over, then that it takes more commands, before its answer");
        rig = Started();
        rig.Peer.EventBeforeAnswer = [0x04, 0x0E, 0x04, 0x01, 0x18, 0xFC, 0x0C, 0x04, 0x0E, 0x03, 0x01, 0x00, 0x00];
        Check.Null(rig.Chip.Start(), "the chip answers");
        Check.Equal(1, rig.Chip.AnsweredTry, "at once");
        Check.Equal(2, rig.Chip.Port.OtherEvents, "neither was taken for the answer");
        rig.CheckClean();

        Check.Case("A chip that starts a packet as it starts, and never ends it");
        rig = Started();
        rig.Peer.SaysAsItStarts = [0x04, 0xFF, 0xFF, 0x01];
        Check.Null(rig.Chip.Start(), "the chip answers");
        Check.Equal(2, rig.Chip.AnsweredTry, "asked again, the packet given up");
        Check.Equal(11, rig.Chip.Port.Noise, "its bytes are counted, with the answer it swallowed");
        rig.CheckClean();
    }

    private static void ChipSilent()
    {
        Check.Case("A chip that never answers");
        BluetoothRig rig = Started();
        rig.Peer.Silent = true;
        Check.Fails(rig.Chip.Start(), "0C03 not answered, lines 1", "the start fails and says what the line read");
        Check.Equal(0, rig.Chip.AnsweredTry, "no try is said to have been answered");
        Check.That(rig.Log.Mentions("try 2") && rig.Log.Mentions("try 3"), "three tries are in the log");
        rig.CheckClean();

        Check.Case("A chip that never lets a byte come");
        rig = Started();
        rig.Peer.NeverReady = true;
        Check.Fails(rig.Chip.Start(), "0C03 not sent, lines 3", "the start fails and says the line is held");
        Check.Equal(3, rig.Line.Engine.Stalls, "three writes were held up");
        rig.CheckClean();
    }

    private static void Firmware()
    {
        byte[] file = BluetoothRig.MadeUpFirmware(out byte[] written);
        foreach (bool table in new[] { false, true })
        {
            Check.Case($"The chip is given its firmware{(table ? ", the engine picking its clock" : string.Empty)}");
            BluetoothRig rig = Started(table);
            Check.Null(rig.Chip.Start(), "the chip answers");
            Check.Null(rig.Chip.Load(file), "it takes its firmware");
            Check.That(rig.Peer.RunsFirmware && rig.Chip.FirmwareRuns, "and runs it");
            Check.Equal(41, rig.Chip.FirmwareCommands, "every command of the file was taken");
            Check.That(rig.Peer.Written.SequenceEqual(written), "every byte is in the chip, in its order");
            Check.Equal(3000000u, rig.Line.BitsPerSecond, "the line ends at the watch's own speed");
            Check.Equal(new BluetoothVersion(0x0C, 0x0486, 0x6119, 15), rig.Chip.Version, "its version is another");
            Check.Equal("model with a firmware", rig.Chip.Name, "its name too");
            Check.Equal("02:1A:2B:3C:4D:5E", new LinkAddress(false, rig.Chip.Address).ToString(), "and it has an address");
            Check.Equal(0, rig.Peer.Garbled, "nothing reached it at a wrong speed");
            Check.Equal(0, rig.Chip.Port.Noise, "nothing came that is no packet");
            Check.Equal(0, rig.Line.Engine.BadFrames + rig.Line.Engine.Lost, "nothing was badly framed or lost");
            rig.CheckClean();
        }

        Check.Case("A chip that refuses the fastest speeds");
        BluetoothRig slower = Started();
        slower.Peer.RefusedSpeeds = [3000000, 2000000];
        Check.Null(slower.Chip.Start(), "the chip answers");
        Check.Null(slower.Chip.Load(file), "it takes its firmware");
        Check.Equal(1500000u, slower.Line.BitsPerSecond, "at the next speed");
        slower.CheckClean();

        Check.Case("A chip that refuses some with a status alone, and says the start of a packet as its firmware starts");
        uint[] speeds = [3000000, 2000000, 1500000, 1000000];
        for (int refused = 0; refused < speeds.Length; refused++)
        {
            // How much of that packet is read with the answer before it depends on the speed.
            slower = Started();
            slower.Peer.RefusedSpeeds = speeds[..refused];
            slower.Peer.RefusesByStatus = true;
            slower.Peer.SaysAfterFirmware = [0x04, 0xFF, 0x40];
            Check.Null(slower.Chip.Start(), "the chip answers");
            Check.Null(slower.Chip.Load(file), "it takes its firmware");
            Check.Equal(speeds[refused], slower.Line.BitsPerSecond, "at the first speed it takes");
            Check.That(refused == 0 || slower.Log.Mentions("3000 kbit/s: FC18 refused (12)"), "the log says a refusal");
            slower.CheckClean();
        }

        Check.Case("A chip that refuses them all");
        slower = Started();
        slower.Peer.RefusedSpeeds = [3000000, 2000000, 1500000, 1000000];
        Check.Null(slower.Chip.Start(), "the chip answers");
        Check.Null(slower.Chip.Load(file), "it takes its firmware");
        Check.Equal(115200u, slower.Line.BitsPerSecond, "at the first speed");
        slower.CheckClean();
    }

    private static void FirmwareRefused()
    {
        byte[] file = BluetoothRig.MadeUpFirmware(out _);
        Check.Case("Files that are no firmware");
        Check.That(Bcm4381Bluetooth.IsWhole(file, out int commands) && commands == 41, "the made up one is whole");
        Check.That(!Bcm4381Bluetooth.IsWhole(file.AsSpan(0, file.Length - 1), out _), "one that lacks its last byte is not");
        Check.That(!Bcm4381Bluetooth.IsWhole(file.AsSpan(0, file.Length - 7), out _), "nor one that lacks the command that starts it");
        Check.That(!Bcm4381Bluetooth.IsWhole([.. file, 0], out _), "nor one with a byte after it");
        Check.That(!Bcm4381Bluetooth.IsWhole([], out _), "nor an empty one");
        Check.That(!Bcm4381Bluetooth.IsWhole([0x03, 0x0C, 0x00, .. file], out _), "nor one with another command");
        BluetoothRig rig = Started();
        Check.Null(rig.Chip.Start(), "the chip answers");
        Check.Fails(rig.Chip.Load(file.AsSpan(0, 100)), "not whole", "a cut file is refused");
        Check.Equal(0, rig.Peer.Pieces, "with nothing of it given to the chip");
        rig.CheckClean();

        Check.Case("A chip that refuses a piece of its firmware");
        rig = Started();
        rig.Peer.RefusesPiece = 7;
        Check.Null(rig.Chip.Start(), "the chip answers");
        Check.Fails(rig.Chip.Load(file), "FC4C refused (12), command 7 of 41", "the load fails and names it");
        Check.That(!rig.Chip.FirmwareRuns, "and no firmware is said to run");
        rig.CheckClean();

        Check.Case("A chip that does not answer one");
        rig = Started();
        rig.Peer.LosesPiece = 12;
        Check.Null(rig.Chip.Start(), "the chip answers");
        Check.Fails(rig.Chip.Load(file), "FC4C not answered, command 12 of 41", "the load fails and names it");
        rig.CheckClean();

        Check.Case("A chip that does not start with its firmware");
        rig = Started();
        rig.Peer.DiesOfFirmware = true;
        Check.Null(rig.Chip.Start(), "the chip answers");
        Check.Fails(rig.Chip.Load(file), "0C03 not answered by the firmware", "the load fails and says so");
        rig.CheckClean();
    }

    private static void RealFirmware(string path)
    {
        Check.Case($"A real firmware: {Path.GetFileName(path)}");
        byte[] file = File.ReadAllBytes(path);
        BluetoothRig rig = Started();
        Check.That(Bcm4381Bluetooth.IsWhole(file, out int commands), $"the file is whole, {commands} commands");
        Check.Null(rig.Chip.Start(), "the chip answers");
        Check.Null(rig.Chip.Load(file), "it takes the file");
        Check.That(rig.Delay.Total < 3000000, $"the line and the chip hold the start up {rig.Delay.Total / 1000:F0} ms");
        Check.Equal(file.Length - (3 * commands) - 4, rig.Peer.Written.Count, "every byte of it");
        Check.That(rig.Chip.FirmwareMilliseconds is > 900 and < 3000, $"in {rig.Chip.FirmwareMilliseconds} ms on the line's own time");
        foreach (string line in rig.Log.Lines)
        {
            Console.WriteLine($"        {line}");
        }

        rig.CheckClean();
    }

    private static BluetoothRig Started(bool table = false)
    {
        BluetoothRig rig = new();
        GiveTable(rig, table);
        Check.Null(rig.Line.Start(), "the line starts");
        return rig;
    }

    private static void GiveTable(BluetoothRig rig, bool table)
    {
        if (table)
        {
            rig.Clocks.LevelsValue = 0x21;
            rig.Clocks.Table = BluetoothRig.UsualTable();
        }
    }
}
