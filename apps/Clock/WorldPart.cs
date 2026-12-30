// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;
using System.Collections.Generic;
using GlieseOS.Sdk;

namespace ClockApp;

/// <summary>The time in other cities, and the page that adds one.</summary>
internal sealed class WorldPart : ClockPart
{
    private const int MinutesInHour = 60;

    private readonly KeptState _state;
    private readonly WorldClock _world;

    /// <summary>The cities of the page that adds one, in the order of its rows.</summary>
    private List<WorldCity> _others = [];
    private bool _adding;

    /// <summary>The city the dialog asks about.</summary>
    private WorldCity? _asked;

    /// <summary>The time the page shown was last filled at, with how the clock counted it.</summary>
    private (DateTime Here, int Offset, bool Clock24) _filled;

    public override string Title => "World clock";

    public WorldPart(KeptState state)
    {
        _state = state;
        _world = state.World;
        App.On("add-city", OnAdd);
        App.On("choose-city", OnChoose);
        App.On("ask-city", OnAsk);
        App.On("removed-city", OnRemoved);
    }

    public override string Summary()
    {
        return _world.Chosen.Count == 0 ? "No city" : $"{_world.Chosen[0].Name} {TimeIn(_world.Chosen[0], Read(), out _)}";
    }

    public override void Open()
    {
        _adding = false;
        FillChosen(Read());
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

    public override void Pass()
    {
        (DateTime Here, int Offset, bool Clock24) now = Read();
        if (now == _filled)
        {
            return;
        }

        if (_adding)
        {
            FillOthers(now);
        }
        else
        {
            FillChosen(now);
        }
    }

    private void FillChosen((DateTime Here, int Offset, bool Clock24) now)
    {
        _filled = now;
        List<CardRow> rows = [];
        foreach (WorldCity city in _world.Chosen)
        {
            string time = TimeIn(city, now, out string day);
            rows.Add(new CardRow($"{city.Name}, {Difference(city, now)}", $"{time}{day}", RowSwitch.None));
        }

        App.Find("cities-card").SetCardRows(rows, "ask-city", string.Empty);
        App.Find("world-note").SetText($"Here it is {TimeText.Offset(now.Offset)}, the time zone of Settings.");
    }

    private void FillOthers((DateTime Here, int Offset, bool Clock24) now)
    {
        _filled = now;
        _others = _world.Others();
        List<ListRow> rows = [];
        foreach (WorldCity city in _others)
        {
            string time = TimeIn(city, now, out string day);
            rows.Add(new ListRow(RowIcon.None, city.Name, $"{time}{day}", string.Empty));
        }

        App.Find("cities-list").SetRows(rows);
    }

    private void OnAdd()
    {
        if (_world.Chosen.Count >= MostRows)
        {
            Notice($"There is room for {MostRows} cities. Tap one to remove it first.");
            return;
        }

        _adding = true;
        FillOthers(Read());
        Show("cities");
    }

    private void OnChoose()
    {
        int index = App.Find("cities-list").SelectedIndex;
        if (index >= 0 && index < _others.Count)
        {
            _world.Add(_others[index]);
            _state.Save();
            App.Log($"city {_others[index].Name} added");
        }

        Open();
    }

    /// <summary>A city was tapped: whether to remove it.</summary>
    private void OnAsk()
    {
        int index = App.Find("cities-card").SelectedIndex;
        if (index >= 0 && index < _world.Chosen.Count)
        {
            _asked = _world.Chosen[index];
            Element dialog = App.Find("city-dialog");
            dialog.SetText($"{_asked.Name}, from the cities shown.");
            dialog.Show();
        }
    }

    private void OnRemoved()
    {
        if (_asked is not null)
        {
            _world.Remove(_asked);
            _state.Save();
            App.Log($"city {_asked.Name} removed");
        }

        FillChosen(Read());
    }

    /// <summary>The minute the device shows, its difference with UTC, and whether its clock counts 24 hours.</summary>
    private static (DateTime Here, int Offset, bool Clock24) Read()
    {
        LocalTime now = Phone.Time;
        return (new DateTime((int)now.Year, (int)now.Month, (int)now.Day, (int)now.Hour, (int)now.Minute, 0), Phone.TimeOffset, Phone.Clock24);
    }

    /// <summary>The time in a city.</summary>
    /// <param name="day">The day there, after the time: nothing when it is the one here.</param>
    private static string TimeIn(WorldCity city, (DateTime Here, int Offset, bool Clock24) now, out string day)
    {
        DateTime utc = now.Here.AddMinutes(-now.Offset);
        DateTime there = utc.AddMinutes(city.OffsetAt(utc));
        int days = (there.Date - now.Here.Date).Days;
        day = days == 0 ? string.Empty : days > 0 ? " tomorrow" : " yesterday";
        return TimeText.Write((there.Hour * MinutesInHour) + there.Minute, now.Clock24);
    }

    /// <summary>How far a city's clock is from the one here: "+8 h", "-3 h 30", "same time".</summary>
    private static string Difference(WorldCity city, (DateTime Here, int Offset, bool Clock24) now)
    {
        int minutes = city.OffsetAt(now.Here.AddMinutes(-now.Offset)) - now.Offset;
        if (minutes == 0)
        {
            return "same time";
        }

        int whole = Math.Abs(minutes);
        string rest = whole % MinutesInHour == 0 ? string.Empty : $" {TimeText.TwoDigits(whole % MinutesInHour)}";
        return $"{(minutes < 0 ? '-' : '+')}{whole / MinutesInHour} h{rest}";
    }
}
