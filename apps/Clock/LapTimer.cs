// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System.Collections.Generic;

namespace ClockApp;

/// <summary>
/// A stopwatch, with laps. It counts on the time since the system started, whatever the clock
/// does. That time wraps after 49 days, which a stopwatch that was started before goes over
/// without a jump. Each time here is in milliseconds.
/// </summary>
internal sealed class LapTimer
{
    /// <summary>The most laps it keeps.</summary>
    public const int MaxLaps = 99;

    private readonly List<long> _laps = [];

    public bool Running { get; private set; }

    /// <summary>When it was last started.</summary>
    public uint Started { get; private set; }

    /// <summary>What it had counted before.</summary>
    public long Before { get; private set; }

    /// <summary>What it had counted at the end of each lap, first to last.</summary>
    public IReadOnlyList<long> Laps => _laps;

    /// <summary>Takes up a stopwatch as its other properties had it.</summary>
    public void Restore(bool running, uint started, long before, List<long> laps)
    {
        Running = running;
        Started = started;
        Before = before;
        _laps.Clear();
        _laps.AddRange(laps);
    }

    public void Start(uint now)
    {
        if (!Running)
        {
            Started = now;
            Running = true;
        }
    }

    public void Stop(uint now)
    {
        Before = Elapsed(now);
        Running = false;
    }

    /// <summary>Ends a lap.</summary>
    /// <returns>False when it does not run, or has as many laps as it keeps.</returns>
    public bool Lap(uint now)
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
        Before = 0;
        _laps.Clear();
    }

    /// <summary>What it has counted.</summary>
    public long Elapsed(uint now)
    {
        return Running ? Before + unchecked(now - Started) : Before;
    }

    /// <summary>How long a lap was, by its place.</summary>
    public long LapLength(int index)
    {
        return index == 0 ? _laps[0] : _laps[index] - _laps[index - 1];
    }
}
