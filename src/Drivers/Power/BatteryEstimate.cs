using System;

namespace GlieseOS.Drivers.Power;

/// <summary>
/// How full the battery is, worked out of what the power chip measures: it gives no
/// percentage.
/// <para>
/// The voltage says it, once what the current takes from it or adds to it is put back. But a
/// battery takes minutes to come to rest: taken off its charger it reads several percent too
/// full at first. So the charge is counted, from the current and the time, and the count is
/// drawn slowly to what the voltage says, which keeps it from drifting.
/// </para>
/// </summary>
internal sealed class BatteryEstimate
{
    /// <summary>Over how long the voltage is averaged, once the count has gone on for that long. Before that it is averaged since the start.</summary>
    private const double WindowMilliseconds = 10 * 60 * 1000;

    /// <summary>The part of the charge that is not shown, in percent: at 0 the watch still has it, as with the watch's own system.</summary>
    private const double Reserve = 3;

    /// <summary>How far the charge has to be from the number shown for another to be: past the middle between two, so that it does not go back and forth.</summary>
    private const double ShownStep = 0.7;

    /// <summary>The same for a number that goes against the current: a watch that draws on its battery does not show more, unless what it showed was wrong.</summary>
    private const double ShownStepAgainst = 3;

    private const double MillisecondsPerHour = 60 * 60 * 1000;
    private const double MicroamperesPerMilliampere = 1000;
    private const double NanovoltsPerMillivolt = 1000000;

    private readonly BatteryProfile _battery;

    /// <summary>When the last reading was taken, and how long the count has gone on.</summary>
    private long _last;
    private double _counted;

    public BatteryEstimate(BatteryProfile battery)
    {
        _battery = battery;
    }

    /// <summary>Whether a reading was taken yet: the figures below mean nothing before.</summary>
    public bool IsKnown { get; private set; }

    /// <summary>How full the battery is, from 0 to 100, and what the last voltage alone says of it.</summary>
    public double Percent { get; private set; }
    public double PercentByVoltage { get; private set; }

    /// <summary>The voltage the battery would have at rest, in millivolts, by the last reading.</summary>
    public double RestMillivolts { get; private set; }

    /// <summary>The whole number to show, 0 when the watch is about to turn off.</summary>
    public int Shown { get; private set; }

    /// <summary>Counts a reading in.</summary>
    /// <param name="milliseconds">When it was made, on a clock that only goes forward.</param>
    /// <returns>False for a reading that says nothing of the battery: it is left out.</returns>
    public bool Take(BatteryReading reading, long milliseconds)
    {
        if (!reading.HasBattery || !reading.GaugeMeasures || reading.Voltage == 0)
        {
            return false;
        }

        // A current out of the battery takes from its voltage: microamperes by milliohms are nanovolts.
        RestMillivolts = reading.Millivolts + ((double)reading.Microamperes * _battery.Milliohms / NanovoltsPerMillivolt);
        PercentByVoltage = _battery.PercentAt(RestMillivolts);
        double percent = PercentByVoltage;
        if (IsKnown)
        {
            double elapsed = milliseconds - _last;
            double drawn = reading.Microamperes / MicroamperesPerMilliampere * elapsed / MillisecondsPerHour;
            double counted = Percent - (drawn * 100 / _battery.Capacity);
            double weight = elapsed <= 0 ? 0 : elapsed / (elapsed + Math.Min(_counted, WindowMilliseconds));
            percent = counted + (weight * (PercentByVoltage - counted));
            _counted += elapsed;
        }

        // The charger knows better than the voltage when the battery is full.
        bool full = reading.IsPluggedIn && reading.ChargerState == ChargerState.Done;
        if (full)
        {
            percent = 100;
        }

        Percent = Math.Clamp(percent, 0, 100);
        double shown = Math.Max(0, (Percent - Reserve) * 100 / (100 - Reserve));
        bool against = !full && (reading.Microamperes > 0 ? shown > Shown : reading.Microamperes < 0 && shown < Shown);
        if (!IsKnown || Math.Abs(shown - Shown) >= (against ? ShownStepAgainst : ShownStep))
        {
            Shown = (int)Math.Round(shown);
        }

        _last = milliseconds;
        IsKnown = true;
        return true;
    }
}
