// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System.Collections.Generic;
using GlieseOS.Sdk;

namespace ClockApp;

/// <summary>
/// What Clock has the system keep while it is closed: the stopwatch, which goes on, and the
/// cities chosen. It is a text of three lines after its version: the stopwatch, its laps, the
/// cities.
/// </summary>
internal sealed class KeptState
{
    private const string Version = "1";
    private const int Lines = 4;
    private const char CitySeparator = '|';

    public LapTimer Stopwatch { get; } = new();

    public WorldClock World { get; } = new();

    /// <summary>Takes what the system kept, when it kept something.</summary>
    public KeptState()
    {
        string[] lines = App.Kept.Split('\n');
        if (lines.Length != Lines || lines[0] != Version)
        {
            return;
        }

        string[] watch = lines[1].Split(' ');
        List<long> laps = [];
        if (lines[2].Length > 0)
        {
            foreach (string lap in lines[2].Split(' '))
            {
                laps.Add(Read(lap));
            }
        }

        Stopwatch.Restore(watch[0] == "1", (uint)Read(watch[1]), Read(watch[2]), laps);
        World.Choose(lines[3].Split(CitySeparator));
    }

    public void Save()
    {
        List<string> laps = [];
        foreach (long lap in Stopwatch.Laps)
        {
            laps.Add(lap.ToString());
        }

        List<string> cities = [];
        foreach (WorldCity city in World.Chosen)
        {
            cities.Add(city.Name);
        }

        App.Kept = $"{Version}\n{(Stopwatch.Running ? 1 : 0)} {Stopwatch.Started} {Stopwatch.Before}\n{string.Join(' ', laps)}\n{string.Join(CitySeparator, cities)}";
    }
    /// <summary>Reads a number <see cref="Save"/> wrote: digits alone. .NET's own reading of numbers makes the module 10 KB larger.</summary>
    private static long Read(string digits)
    {
        long number = 0;
        foreach (char digit in digits)
        {
            number = (number * 10) + (digit - '0');
        }

        return number;
    }
}
