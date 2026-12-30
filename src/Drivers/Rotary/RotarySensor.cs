using System.Diagnostics;
using System.Threading;
using GlieseOS.Drivers.I2c;

namespace GlieseOS.Drivers.Rotary;

/// <summary>
/// The sensor of the watch's crown as the kernel reads it: at a steady pace, as the touchscreen
/// on the same bus is, by the driver kit's worker or by the kernel's own loop
/// (<see cref="PolledByKernel"/>). What the crown turned adds up until it is taken.
/// </summary>
internal sealed class RotarySensor
{
    /// <summary>The time between two readings, and between two tries while the sensor does not answer.</summary>
    private const long PeriodMilliseconds = 10;
    private const long QuietPeriodMilliseconds = 1000;

    /// <summary>How often the light is read, which only a report says.</summary>
    private const long LightPeriodMilliseconds = 1000;

    /// <summary>How many readings in a row may fail before the tries are spaced out.</summary>
    private const int FailuresBeforeQuiet = 5;

    private readonly Pat9126 _chip;

    private long _lastPoll;
    private long _lastLight;
    private int _failuresInARow;

    /// <summary>What the crown turned and nobody took yet. The worker adds to it, the kernel's loop takes it.</summary>
    private int _turned;

    public RotarySensor(Pat9126 chip)
    {
        _chip = chip;
    }

    /// <summary>The sensor the kernel runs with, null on a machine without one.</summary>
    public static RotarySensor? Current { get; private set; }

    /// <summary>True when nothing of the driver kit reads the sensor: the kernel's loop calls <see cref="PollIfDue"/>.</summary>
    public bool PolledByKernel { get; set; }

    /// <summary>What was read since the start: readings, the ones that failed, and how far the crown turned each way.</summary>
    public int Readings { get; private set; }

    public int Failures { get; private set; }

    public int Forward { get; private set; }

    public int Backward { get; private set; }

    /// <summary>How the last reading ended, and how bright what the sensor sees was last.</summary>
    public I2cStatus LastStatus { get; private set; }

    public byte Light { get; private set; }

    /// <summary>Makes a sensor the kernel's, or takes it away with null.</summary>
    public static void Use(RotarySensor? sensor)
    {
        Current = sensor;
    }

    /// <summary>Takes how far the crown turned since the last call, in the sensor's steps. Any thread.</summary>
    public int Take()
    {
        return Interlocked.Exchange(ref _turned, 0);
    }

    /// <summary>Reads the sensor if it is time to. Thread context; from one thread only.</summary>
    public void PollIfDue()
    {
        long now = Stopwatch.GetTimestamp() * 1000 / Stopwatch.Frequency;
        if (now - _lastPoll < (_failuresInARow >= FailuresBeforeQuiet ? QuietPeriodMilliseconds : PeriodMilliseconds))
        {
            return;
        }

        _lastPoll = now;
        LastStatus = _chip.ReadMotion(out int counts);
        if (LastStatus != I2cStatus.Done)
        {
            Failures++;
            _failuresInARow++;
            return;
        }

        _failuresInARow = 0;
        Readings++;
        if (counts != 0)
        {
            Forward += counts > 0 ? counts : 0;
            Backward -= counts < 0 ? counts : 0;
            Interlocked.Add(ref _turned, counts);
        }

        if (now - _lastLight >= LightPeriodMilliseconds && _chip.ReadLight(out byte light) == I2cStatus.Done)
        {
            _lastLight = now;
            Light = light;
        }
    }
}
