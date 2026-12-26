using System.Collections.Generic;
using GlieseOS.Timekeeping;

namespace GlieseOS.Apps.Clock;

/// <summary>The stopwatch and its laps, the last one first.</summary>
internal sealed class StopwatchPart : ClockPart
{
    /// <summary>How often the time is written while it runs, in milliseconds.</summary>
    private const long Period = 50;

    private long _written;

    public override string Title => "Stopwatch";

    public StopwatchPart(AppHost app) : base(app)
    {
        app.On("go-stopwatch", OnGo);
        app.On("lap-stopwatch", OnLap);
    }

    public override string Summary()
    {
        LapTimer watch = Timekeeper.Stopwatch;
        long elapsed = watch.Elapsed(Timekeeper.Milliseconds);

        // Whole seconds: the row is not looked at for more.
        string seconds = DurationText.Left(elapsed / 1000 * 1000);
        return watch.Running ? $"{seconds}, running" : elapsed == 0 ? "At 0:00" : $"{seconds}, stopped";
    }

    public override void Open()
    {
        Fill();
        Show("stopwatch");
    }

    public override void Pass()
    {
        long now = Timekeeper.Milliseconds;
        if (Timekeeper.Stopwatch.Running && now - _written >= Period)
        {
            FillElapsed(now);
        }
    }

    private void Fill()
    {
        LapTimer watch = Timekeeper.Stopwatch;
        long now = Timekeeper.Milliseconds;
        FillElapsed(now);
        Element("stopwatch-go").SetText(watch.Running ? "Stop" : "Start");
        Element("stopwatch-lap").SetText(watch.Running ? "Lap" : "Reset");
        if (watch.Running || watch.Elapsed(now) > 0)
        {
            Element("stopwatch-lap").Show();
        }
        else
        {
            Element("stopwatch-lap").Hide();
        }

        List<ListRow> rows = [];
        for (int i = watch.Laps.Count - 1; i >= 0; i--)
        {
            rows.Add(new ListRow(RowIcon.None, DurationText.Elapsed(watch.LapLength(i)), $"Lap {i + 1}", DurationText.Elapsed(watch.Laps[i])));
        }

        Element("laps").SetRows(rows);
    }

    private void FillElapsed(long now)
    {
        _written = now;
        Element("elapsed").SetText(DurationText.Elapsed(Timekeeper.Stopwatch.Elapsed(now)));
    }

    private void OnGo()
    {
        LapTimer watch = Timekeeper.Stopwatch;
        long now = Timekeeper.Milliseconds;
        if (watch.Running)
        {
            watch.Stop(now);
        }
        else
        {
            watch.Start(now);
        }

        Log($"stopwatch {(watch.Running ? "started" : "stopped")} at {DurationText.Elapsed(watch.Elapsed(now))}");
        Fill();
    }

    private void OnLap()
    {
        LapTimer watch = Timekeeper.Stopwatch;
        if (!watch.Running)
        {
            watch.Reset();
            Log("stopwatch reset");
        }
        else if (watch.Lap(Timekeeper.Milliseconds))
        {
            Log($"lap {watch.Laps.Count} at {DurationText.Elapsed(watch.Laps[^1])}");
        }

        Fill();
    }
}
