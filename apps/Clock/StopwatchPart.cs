// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System.Collections.Generic;
using GlieseOS.Sdk;

namespace ClockApp;

/// <summary>The stopwatch and its laps, the last one first.</summary>
internal sealed class StopwatchPart : ClockPart
{
    private readonly KeptState _state;
    private readonly LapTimer _watch;
    private readonly Element _elapsed = App.Find("elapsed");

    public override string Title => "Stopwatch";

    public StopwatchPart(KeptState state)
    {
        _state = state;
        _watch = state.Stopwatch;
        App.On("go-stopwatch", OnGo);
        App.On("lap-stopwatch", OnLap);
    }

    public override string Summary()
    {
        long elapsed = _watch.Elapsed(Phone.Uptime);

        // Whole seconds: the row is not looked at for more.
        string seconds = LengthText.Left(elapsed / 1000 * 1000);
        return _watch.Running ? $"{seconds}, running" : elapsed == 0 ? "At 0:00" : $"{seconds}, stopped";
    }

    public override void Open()
    {
        Fill();
        Show("stopwatch");
    }

    public override void Tick()
    {
        if (_watch.Running)
        {
            FillElapsed();
        }
    }

    private void Fill()
    {
        FillElapsed();
        App.Find("stopwatch-go").SetText(_watch.Running ? "Stop" : "Start");
        Element lap = App.Find("stopwatch-lap");
        lap.SetText(_watch.Running ? "Lap" : "Reset");
        if (_watch.Running || _watch.Elapsed(Phone.Uptime) > 0)
        {
            lap.Show();
        }
        else
        {
            lap.Hide();
        }

        List<ListRow> rows = [];
        for (int i = _watch.Laps.Count - 1; i >= 0; i--)
        {
            rows.Add(new ListRow(RowIcon.None, LengthText.Elapsed(_watch.LapLength(i)), $"Lap {i + 1}", LengthText.Elapsed(_watch.Laps[i])));
        }

        App.Find("laps").SetRows(rows);
    }

    private void FillElapsed()
    {
        _elapsed.SetText(LengthText.Elapsed(_watch.Elapsed(Phone.Uptime)));
    }

    private void OnGo()
    {
        uint now = Phone.Uptime;
        if (_watch.Running)
        {
            _watch.Stop(now);
        }
        else
        {
            _watch.Start(now);
        }

        _state.Save();
        App.Log($"stopwatch {(_watch.Running ? "started" : "stopped")} at {LengthText.Elapsed(_watch.Elapsed(now))}");
        Fill();
    }

    private void OnLap()
    {
        if (!_watch.Running)
        {
            _watch.Reset();
            App.Log("stopwatch reset");
        }
        else if (_watch.Lap(Phone.Uptime))
        {
            App.Log($"lap {_watch.Laps.Count} at {LengthText.Elapsed(_watch.Laps[^1])}");
        }

        _state.Save();
        Fill();
    }
}
