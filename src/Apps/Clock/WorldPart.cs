using System;
using System.Collections.Generic;
using GlieseOS.Layout;
using GlieseOS.Timekeeping;
using GlieseOS.Ui.Blocks;

namespace GlieseOS.Apps.Clock;

/// <summary>The time in other cities, and the page that adds one.</summary>
internal sealed class WorldPart : ClockPart
{
    private const int MinutesInHour = 60;

    private readonly AppHost _app;

    /// <summary>The cities of the page that adds one, in the order of its rows.</summary>
    private List<WorldCity> _others = [];
    private bool _adding;

    /// <summary>The city the dialog asks about.</summary>
    private WorldCity? _asked;

    public override string Title => "World clock";

    public WorldPart(AppHost app) : base(app)
    {
        _app = app;
        app.On("add-city", OnAdd);
        app.On("choose-city", OnChoose);
        app.On("ask-city", OnAsk);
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
            rows.Add(new CardRow(_app, $"{cities[i].Name}, {Difference(cities[i])}", $"{time}{day}", null, "ask-city"));
        }

        ((CardBlock)Element("cities-card")).SetRows(rows);
        Element("world-note").SetText($"The watch is on {ClockText.Offset(WatchSettings.TimeOffset)}, the time zone of Settings.");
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
            Element("city-dialog").SetText($"{_asked.Name}, from the cities shown.");
            Element("city-dialog").Show();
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
    /// <param name="day">The day there, after the time: nothing when it is the watch's.</param>
    private static string TimeIn(WorldCity city, out string day)
    {
        DateTime utc = WatchClock.Utc;
        DateTime there = utc.AddMinutes(city.OffsetAt(utc));
        int days = (there.Date - WatchClock.Now.Date).Days;
        day = days == 0 ? string.Empty : days > 0 ? " tomorrow" : " yesterday";
        return ClockText.Time(there.Hour, there.Minute, WatchSettings.Clock24);
    }

    /// <summary>How far a city's clock is from the watch's: "+8 h", "-3 h 30", "same time".</summary>
    private static string Difference(WorldCity city)
    {
        int minutes = city.OffsetAt(WatchClock.Utc) - WatchSettings.TimeOffset;
        if (minutes == 0)
        {
            return "same time";
        }

        int whole = Math.Abs(minutes);
        string rest = whole % MinutesInHour == 0 ? string.Empty : $" {ClockText.TwoDigits(whole % MinutesInHour)}";
        return $"{(minutes < 0 ? '-' : '+')}{whole / MinutesInHour} h{rest}";
    }
}
