using System;
using System.Collections.Generic;
using Aura.UI.Touch;
using GlieseOS.Timekeeping;

namespace GlieseOS.Apps.Clock;

/// <summary>The time in other cities, and the page that adds one.</summary>
internal sealed class WorldPart : ClockPart
{
    private const int MinutesInHour = 60;

    /// <summary>The cities of the page that adds one, in the order of its rows.</summary>
    private List<WorldCity> _others = [];
    private bool _adding;

    /// <summary>The city the dialog asks about.</summary>
    private WorldCity? _asked;

    public override string Title => "World clock";

    public WorldPart(AppHost app) : base(app)
    {
        app.On("add-city", OnAdd);
        app.On("choose-city", OnChoose);
        app.On("removed-city", OnRemoved);
    }

    public override string Summary()
    {
        IReadOnlyList<WorldCity> cities = Timekeeper.World.Chosen;
        return cities.Count == 0 ? "No city" : $"{cities[0].Name} {TimeIn(cities[0], out _)}";
    }

    public override void Open()
    {
        _adding = false;
        FillChosen();
        Show("world");
    }

    public override bool Back()
    {
        if (!_adding)
        {
            return false;
        }

        Open();
        return true;
    }

    public override void Refresh()
    {
        if (_adding)
        {
            FillOthers();
        }
        else
        {
            FillChosen();
        }
    }

    private void FillChosen()
    {
        IReadOnlyList<WorldCity> cities = Timekeeper.World.Chosen;
        List<CardRow> rows = [];
        for (int i = 0; i < cities.Count; i++)
        {
            string time = TimeIn(cities[i], out string day);
            rows.Add(new CardRow($"{cities[i].Name}, {Difference(cities[i])}", $"{time}{day}", null, OnAsk));
        }

        Element("cities-card").SetCardRows(rows);
        Element("world-note").Text = $"Here it is {ClockText.Offset(SystemClock.TimeOffset)}, the time zone of Settings.";
    }

    private void FillOthers()
    {
        _others = Timekeeper.World.Others();
        List<ListRow> rows = [];
        for (int i = 0; i < _others.Count; i++)
        {
            string time = TimeIn(_others[i], out string day);
            rows.Add(new ListRow(RowIcon.None, _others[i].Name, $"{time}{day}", string.Empty));
        }

        Element("cities-list").SetRows(rows);
    }

    private void OnAdd()
    {
        if (Timekeeper.World.Chosen.Count >= MostRows)
        {
            Notice($"There is room for {MostRows} cities. Tap one to remove it first.");
            return;
        }

        _adding = true;
        FillOthers();
        Show("cities");
    }

    private void OnChoose()
    {
        int index = Element("cities-list").SelectedIndex;
        if (index >= 0 && index < _others.Count)
        {
            Timekeeper.World.Add(_others[index]);
            Log($"city {_others[index].Name} added");
        }

        Open();
    }

    /// <summary>A city was tapped: whether to remove it.</summary>
    private void OnAsk()
    {
        IReadOnlyList<WorldCity> cities = Timekeeper.World.Chosen;
        int index = Element("cities-card").SelectedIndex;
        if (index >= 0 && index < cities.Count)
        {
            _asked = cities[index];
            Element("city-dialog").Text = $"{_asked.Name}, from the cities shown.";
            Element("city-dialog").Visible = true;
        }
    }

    private void OnRemoved()
    {
        if (_asked is not null)
        {
            Timekeeper.World.Remove(_asked);
            Log($"city {_asked.Name} removed");
        }

        FillChosen();
    }

    /// <summary>The time in a city now.</summary>
    /// <param name="day">The day there, after the time: nothing when it is the one here.</param>
    private static string TimeIn(WorldCity city, out string day)
    {
        DateTime utc = SystemClock.Utc;
        DateTime there = utc.AddMinutes(city.OffsetAt(utc));
        int days = (there.Date - SystemClock.Now.Date).Days;
        day = days == 0 ? string.Empty : days > 0 ? " tomorrow" : " yesterday";
        return ClockText.Time(there.Hour, there.Minute, SystemClock.Counts24);
    }

    /// <summary>How far a city's clock is from the one here: "+8 h", "-3 h 30", "same time".</summary>
    private static string Difference(WorldCity city)
    {
        int minutes = city.OffsetAt(SystemClock.Utc) - SystemClock.TimeOffset;
        if (minutes == 0)
        {
            return "same time";
        }

        int whole = Math.Abs(minutes);
        string rest = whole % MinutesInHour == 0 ? string.Empty : $" {ClockText.TwoDigits(whole % MinutesInHour)}";
        return $"{(minutes < 0 ? '-' : '+')}{whole / MinutesInHour} h{rest}";
    }
}
