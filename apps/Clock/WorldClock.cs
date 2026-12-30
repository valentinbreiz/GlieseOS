// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System.Collections.Generic;

namespace ClockApp;

/// <summary>The cities Clock can show the time of, by their names, and those that were chosen.</summary>
internal sealed class WorldClock
{
    private static readonly WorldCity[] s_all =
    [
        new("Adelaide", 570, SummerTime.Australia),
        new("Anchorage", -540, SummerTime.NorthAmerica),
        new("Athens", 120, SummerTime.Europe),
        new("Auckland", 720, SummerTime.NewZealand),
        new("Bangkok", 420, SummerTime.None),
        new("Beijing", 480, SummerTime.None),
        new("Berlin", 60, SummerTime.Europe),
        new("Bogotá", -300, SummerTime.None),
        new("Brisbane", 600, SummerTime.None),
        new("Brussels", 60, SummerTime.Europe),
        new("Buenos Aires", -180, SummerTime.None),
        new("Chicago", -360, SummerTime.NorthAmerica),
        new("Delhi", 330, SummerTime.None),
        new("Denver", -420, SummerTime.NorthAmerica),
        new("Dhaka", 360, SummerTime.None),
        new("Dubai", 240, SummerTime.None),
        new("Geneva", 60, SummerTime.Europe),
        new("Halifax", -240, SummerTime.NorthAmerica),
        new("Helsinki", 120, SummerTime.Europe),
        new("Hong Kong", 480, SummerTime.None),
        new("Honolulu", -600, SummerTime.None),
        new("Istanbul", 180, SummerTime.None),
        new("Jakarta", 420, SummerTime.None),
        new("Johannesburg", 120, SummerTime.None),
        new("Karachi", 300, SummerTime.None),
        new("Kathmandu", 345, SummerTime.None),
        new("Lagos", 60, SummerTime.None),
        new("Lima", -300, SummerTime.None),
        new("Lisbon", 0, SummerTime.Europe),
        new("London", 0, SummerTime.Europe),
        new("Los Angeles", -480, SummerTime.NorthAmerica),
        new("Madrid", 60, SummerTime.Europe),
        new("Mexico City", -360, SummerTime.None),
        new("Montréal", -300, SummerTime.NorthAmerica),
        new("Moscow", 180, SummerTime.None),
        new("Nairobi", 180, SummerTime.None),
        new("New York", -300, SummerTime.NorthAmerica),
        new("Nouméa", 660, SummerTime.None),
        new("Paris", 60, SummerTime.Europe),
        new("Perth", 480, SummerTime.None),
        new("Phoenix", -420, SummerTime.None),
        new("Reykjavik", 0, SummerTime.None),
        new("Rome", 60, SummerTime.Europe),
        new("São Paulo", -180, SummerTime.None),
        new("Seoul", 540, SummerTime.None),
        new("Singapore", 480, SummerTime.None),
        new("Stockholm", 60, SummerTime.Europe),
        new("Sydney", 600, SummerTime.Australia),
        new("Tahiti", -600, SummerTime.None),
        new("Tokyo", 540, SummerTime.None),
        new("Toronto", -300, SummerTime.NorthAmerica)
    ];

    private readonly List<WorldCity> _chosen = [];

    public static IReadOnlyList<WorldCity> All => s_all;

    /// <summary>The cities shown, in the order they were chosen.</summary>
    public IReadOnlyList<WorldCity> Chosen => _chosen;

    /// <summary>The clock starts with a city west of Europe, one in it and one east of it.</summary>
    public WorldClock()
    {
        Choose(["New York", "Paris", "Tokyo"]);
    }

    /// <summary>Chooses the cities of those names, and no other. A name no city has is passed over.</summary>
    public void Choose(string[] names)
    {
        _chosen.Clear();
        foreach (string name in names)
        {
            foreach (WorldCity city in s_all)
            {
                if (city.Name == name)
                {
                    Add(city);
                }
            }
        }
    }

    public void Add(WorldCity city)
    {
        if (!_chosen.Contains(city))
        {
            _chosen.Add(city);
        }
    }

    public void Remove(WorldCity city)
    {
        _chosen.Remove(city);
    }

    /// <summary>The cities that are not chosen, by their names.</summary>
    public List<WorldCity> Others()
    {
        List<WorldCity> others = [];
        for (int i = 0; i < s_all.Length; i++)
        {
            if (!_chosen.Contains(s_all[i]))
            {
                others.Add(s_all[i]);
            }
        }

        return others;
    }
}
