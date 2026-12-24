using System.Diagnostics;
using Cosmos.Kernel.HAL.Devices.Input;
using GlieseOS.Drivers.I2c;

namespace GlieseOS.Drivers.Touch;

/// <summary>
/// The watch's touchscreen, as the pointer its driver publishes to Cosmos: the first finger
/// on the panel is the pointer, and it presses while it touches.
/// <para>
/// The controller is asked for a report at a steady pace, its interrupt line not being used.
/// The driver kit asks when the kernel has a worker thread for it; without one, which is the
/// case when the kernel gets no timer interrupt, the kernel's own loop does
/// (<see cref="PolledByKernel"/>).
/// </para>
/// </summary>
internal sealed class TouchScreen : IPointer
{
    /// <summary>The time between two reports, and between two tries while the controller does not answer.</summary>
    private const long PeriodMilliseconds = 8;
    private const long QuietPeriodMilliseconds = 1000;

    /// <summary>How many reports in a row may fail before the finger is taken as lifted, and before the tries are spaced out.</summary>
    private const int FailuresBeforeLift = 3;
    private const int FailuresBeforeQuiet = 5;

    private readonly Nt38350 _chip;

    private long _lastPoll;
    private int _failuresInARow;

    public TouchScreen(Nt38350 chip)
    {
        _chip = chip;
    }

    /// <summary>The touchscreen the kernel runs with, null on a machine without one.</summary>
    public static TouchScreen? Current { get; private set; }

    /// <inheritdoc/>
    public string Name => "nt38350";

    /// <summary>Where the driver's reports go, once the pointer is published.</summary>
    public PointerSink? Sink { get; set; }

    /// <summary>True when nothing of the driver kit asks for reports: the kernel's loop calls <see cref="PollIfDue"/>.</summary>
    public bool PolledByKernel { get; set; }

    /// <summary>The controller, for what it says of itself.</summary>
    public Nt38350 Chip => _chip;

    /// <summary>Whether a finger is on the panel, and where it is or last was, in the controller's range.</summary>
    public bool Down { get; private set; }

    public int X { get; private set; }

    public int Y { get; private set; }

    /// <summary>What was read since the start: reports, the ones that failed, function pages and firmware restarts.</summary>
    public int Reports { get; private set; }

    public int Failures { get; private set; }

    public int FunctionPages { get; private set; }

    public int Restarts { get; private set; }

    /// <summary>How the last report ended, and the last function page's function and code.</summary>
    public I2cStatus LastStatus { get; private set; }

    public byte LastFunction { get; private set; }

    public byte LastCode { get; private set; }

    /// <summary>Makes a touchscreen the kernel's, or takes it away with null.</summary>
    public static void Use(TouchScreen? screen)
    {
        Current = screen;
    }

    /// <summary>Reads a report if one is due. Thread context; from one thread only.</summary>
    public void PollIfDue()
    {
        long now = Stopwatch.GetTimestamp();
        long period = _failuresInARow >= FailuresBeforeQuiet ? QuietPeriodMilliseconds : PeriodMilliseconds;
        if (now - _lastPoll < period * Stopwatch.Frequency / 1000)
        {
            return;
        }

        _lastPoll = now;
        Poll();
    }

    /// <summary>Reads a report and tells Cosmos what changed.</summary>
    private void Poll()
    {
        I2cStatus status = _chip.ReadReport(out TouchReport report);
        LastStatus = status;
        if (status != I2cStatus.Done)
        {
            // One report lost under a finger is not the finger lifting.
            Failures++;
            _failuresInARow++;
            if (_failuresInARow >= FailuresBeforeLift)
            {
                Lift();
            }

            return;
        }

        _failuresInARow = 0;
        Reports++;
        switch (report.Kind)
        {
            case TouchReportKind.FirmwareRestarted:
                Restarts++;
                Lift();
                return;
            case TouchReportKind.Function:
                FunctionPages++;
                LastFunction = report.Function;
                LastCode = report.Code;
                Lift();
                return;
        }

        if (!report.Down)
        {
            Lift();
            return;
        }

        if (Down && report.X == X && report.Y == Y)
        {
            return;
        }

        X = report.X;
        Y = report.Y;
        Down = true;

        // The position first: Cosmos applies the button of an absolute report and not its
        // position, and a press must find the pointer already under the finger.
        PointerPlacement.Place(X, Y, _chip.MaxX, _chip.MaxY);
        Sink?.ReportAbsolute(X, Y, PointerButtons.Left);
    }

    private void Lift()
    {
        if (!Down)
        {
            return;
        }

        Down = false;
        Sink?.ReportAbsolute(X, Y, PointerButtons.None);
    }
}
