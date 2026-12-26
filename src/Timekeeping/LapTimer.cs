using System.Collections.Generic;

namespace GlieseOS.Timekeeping;

/// <summary>
/// A stopwatch, with laps. It counts on the processor's counter, whatever the clock does. Each
/// time here is in milliseconds.
/// </summary>
internal sealed class LapTimer
{
    /// <summary>The most laps it keeps.</summary>
    public const int MaxLaps = 99;

    private readonly List<long> _laps = [];

    /// <summary>When it was last started, and what it had counted before.</summary>
    private long _started;
    private long _before;

    public bool Running { get; private set; }

    /// <summary>What it had counted at the end of each lap, first to last.</summary>
    public IReadOnlyList<long> Laps => _laps;

    public void Start(long now)
    {
        if (!Running)
        {
            _started = now;
            Running = true;
        }
    }

    public void Stop(long now)
    {
        _before = Elapsed(now);
        Running = false;
    }

    /// <summary>Ends a lap.</summary>
    /// <returns>False when it does not run, or has as many laps as it keeps.</returns>
    public bool Lap(long now)
    {
        if (!Running || _laps.Count >= MaxLaps)
        {
            return false;
        }

        _laps.Add(Elapsed(now));
        return true;
    }

    /// <summary>Stops it, at 0 and with no lap.</summary>
    public void Reset()
    {
        Running = false;
        _before = 0;
        _laps.Clear();
    }

    /// <summary>What it has counted.</summary>
    public long Elapsed(long now)
    {
        return Running ? _before + now - _started : _before;
    }

    /// <summary>How long a lap was, by its place.</summary>
    public long LapLength(int index)
    {
        return index == 0 ? _laps[0] : _laps[index] - _laps[index - 1];
    }
}
