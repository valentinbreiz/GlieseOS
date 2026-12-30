using System;
using System.Threading;
using GlieseOS.Drivers.I2c;
using GlieseOS.Drivers.Rotary;

namespace GlieseOS.Tests;

/// <summary>The crown's sensor, on the touch controller's bus.</summary>
internal static class CrownChecks
{
    private const uint NoAcknowledgeBit = 1u << 10;

    public static void Run()
    {
        Found();
        Restarting();
        NotFound();
        Motion();
        Pace();
    }

    private static void Found()
    {
        Check.Case("The crown's sensor answers");
        Rig rig = Rig.Started();
        rig.Crown.Turn(33);
        Check.Null(rig.CrownSensor.Start(), "it is found and set");
        Check.Equal(1, rig.Crown.Restarts, "restarts");
        Check.That(rig.Crown.IsSet, "it is awake, on twelve bits, in its finest steps, and protected again");
        Check.Equal(0, rig.Crown.Refused.Count, "settings written while it was protected");
        Check.Equal("4 82 6D 0", $"{rig.Crown[0x4B]:X} {rig.Crown[0x7C]:X} {rig.Crown[0x2B]:X} {rig.Crown[0x2D]:X}", "its other settings");
        Check.Equal(I2cStatus.Done, rig.CrownSensor.ReadMotion(out int counts), "its motion reads");
        Check.Equal(0, counts, "what it counted before it was set is left out");
        Check.Equal(I2cStatus.Done, rig.CrownSensor.ReadLight(out byte light), "its light reads");
        Check.Equal((byte)0x48, light, "light");
        Check.Equal(I2cStatus.Done, rig.Chip.ReadReport(out _), "the touch controller still answers");
        rig.CheckClean();
    }

    private static void Restarting()
    {
        Check.Case("The crown's sensor restarts");
        Rig rig = Rig.Started();
        rig.Crown.Unacknowledged.Clear();
        rig.Crown.CallsMissedByRestart = 0;
        Check.Null(rig.CrownSensor.Start(), "one that acknowledges it and is back at once is set");
        Check.That(rig.Crown.IsSet, "and counts");

        rig = Rig.Started();
        rig.Crown.Unacknowledged.Add(0x7F);
        rig.Crown.CallsMissedByRestart = 12;
        Check.Null(rig.CrownSensor.Start(), "one that acknowledges neither of the first two writes and is long to come back is set");
        Check.That(rig.Crown.IsSet, "and counts");

        rig = Rig.Started();
        rig.Crown.CallsMissedByRestart = int.MaxValue;
        ulong before = rig.Delay.Total;
        Check.Fails(rig.CrownSensor.Start(), "gone after its restart (NoAcknowledge)", "one that never comes back");
        Check.That(rig.Delay.Total - before < 50000, $"after {(rig.Delay.Total - before) / 1000} ms, not a hang");
        Check.Equal(I2cStatus.Done, rig.Chip.ReadReport(out _), "the touch controller still answers");

        foreach (byte register in (byte[])[0x7C, 0x2B, 0x2D, 0x05])
        {
            rig = Rig.Started();
            rig.Crown.Stubborn.Add(register);
            string? failure = rig.CrownSensor.Start();
            Check.That(failure is null, $"a sensor that keeps its own {register:X2} is still read, as by the watch's own system ({failure})");
        }

        foreach (byte register in (byte[])[0x0D, 0x19, 0x4B])
        {
            rig = Rig.Started();
            rig.Crown.Stubborn.Add(register);
            Check.Fails(rig.CrownSensor.Start(), $"setting {register:X2} reads 00", $"one that keeps its own {register:X2} is not");
        }
    }

    private static void NotFound()
    {
        Check.Case("The crown's sensor is not what it should be");
        Rig rig = Rig.Started();
        rig.Crown.Absent = true;
        Check.Fails(rig.CrownSensor.Start(), "NoAcknowledge at 75", "nothing at its address");
        Check.Equal(I2cStatus.Done, rig.Chip.ReadReport(out _), "the touch controller still answers");
        rig.CheckClean();

        rig = Rig.Started();
        rig.Crown.ProductNumber = 0x30;
        Check.Fails(rig.CrownSensor.Start(), "not the sensor (30)", "another chip");
        Check.Equal(0, rig.Crown.Restarts, "and it is not written to");
        rig.CheckClean();

        rig = Rig.Started();
        rig.Crown.KeepsNoSetting = true;
        ulong before = rig.Delay.Total;
        Check.Fails(rig.CrownSensor.Start(), "setting 09 reads 00, not 5A", "a sensor that keeps no setting");
        Check.That(rig.Delay.Total - before < 20000, $"after {(rig.Delay.Total - before) / 1000} ms, not a hang");
        rig.CheckClean();
    }

    private static void Motion()
    {
        Check.Case("The crown turns");
        Rig rig = Rig.Started();
        Check.Null(rig.CrownSensor.Start(), "the sensor starts");
        foreach (int steps in (int[])[1, -1, 15, -15, 127, 128, 255, 256, -128, -129, -256, 2047, -2047])
        {
            rig.Crown.Turn(steps);
            I2cStatus status = rig.CrownSensor.ReadMotion(out int read);
            Check.That(status == I2cStatus.Done && read == steps, $"by {steps}, reads {read}");
        }

        rig.Crown.Turn(5000);
        int total = 0;
        for (int i = 0; i < 4; i++)
        {
            rig.CrownSensor.ReadMotion(out int read);
            total += read;
        }

        Check.Equal(5000, total, "more than a reading holds comes in several");

        rig.Crown.Turn(12);
        rig.Engine.FaultOnNextRead = NoAcknowledgeBit;
        Check.Equal(I2cStatus.NoAcknowledge, rig.CrownSensor.ReadMotion(out int lost), "a reading that is refused says so");
        Check.Equal(0, lost, "and turns nothing");
        rig.CrownSensor.ReadMotion(out lost);
        Check.Equal(12, lost, "the one after it has it all");
        rig.CheckClean();
    }

    private static void Pace()
    {
        Check.Case("The sensor read at its pace");
        Rig rig = Rig.Started();
        Check.Null(rig.CrownSensor.Start(), "the sensor starts");
        RotarySensor sensor = new(rig.CrownSensor);
        rig.Crown.Turn(30);
        sensor.PollIfDue();
        rig.Crown.Turn(-10);
        sensor.PollIfDue();
        Check.Equal(1, sensor.Readings, "two calls at once are one reading");
        Thread.Sleep(20);
        sensor.PollIfDue();
        Check.Equal(20, sensor.Take(), "what it turned both ways adds up");
        Check.Equal(0, sensor.Take(), "and is taken once");
        Check.That(sensor.Forward == 30 && sensor.Backward == 10, $"each way is counted ({sensor.Forward}, {sensor.Backward})");
        Check.Equal((byte)0x48, sensor.Light, "light");

        rig.Crown.Absent = true;
        for (int i = 0; i < 12; i++)
        {
            Thread.Sleep(15);
            sensor.PollIfDue();
        }

        Check.Equal(5, sensor.Failures, "a sensor that went away is asked five times, then once a second");
        rig.CheckClean();
    }
}
