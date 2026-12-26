using System.Collections.Generic;
using GlieseOS.Layout;
using GlieseOS.Timekeeping;
using GlieseOS.Ui.Blocks;

namespace GlieseOS.Apps.Clock;

/// <summary>The timer: the lengths to start it with, then what is left of it.</summary>
internal sealed class TimerPart : ClockPart
{
    private const int Minute = 60;
    private const int Millisecond = 1000;

    /// <summary>The lengths a tap starts, in seconds.</summary>
    private static readonly int[] s_lengths = [Minute, 3 * Minute, 5 * Minute, 10 * Minute, 15 * Minute, 30 * Minute, 60 * Minute];

    /// <summary>What the page was last filled for.</summary>
    private TimerState _state;

    public override string Title => "Timer";

    public TimerPart(AppHost app) : base(app)
    {
        Element("timer-field").Keys = FieldKeys.Duration;
        List<ListRow> rows = [];
        for (int i = 0; i < s_lengths.Length; i++)
        {
            rows.Add(new ListRow(RowIcon.None, DurationText.InWords(s_lengths[i]), string.Empty, string.Empty));
        }

        Element("timer-lengths").SetRows(rows);
        app.On("start-timer", OnLength);
        app.On("edit-timer", OnEdit);
        app.On("set-timer", OnTyped);
        app.On("pause-timer", OnPause);
        app.On("more-timer", OnMore);
        app.On("cancel-timer", OnCancel);
    }

    public override string Summary()
    {
        CountdownTimer timer = Timekeeper.Timer;
        string left = DurationText.Left(timer.Left(Timekeeper.Milliseconds));
        return timer.State switch
        {
            TimerState.Running => $"{left} left",
            TimerState.Paused => $"Paused, {left} left",
            _ => "Not running"
        };
    }

    public override void Open()
    {
        Fill();
        Show("timer");
    }

    public override void Refresh()
    {
        Fill();
    }

    public override void Pass()
    {
        // It ran out, and rang over the page.
        if (Timekeeper.Timer.State != _state)
        {
            Fill();
        }
        else if (_state == TimerState.Running)
        {
            FillLeft();
        }
    }

    private void Fill()
    {
        CountdownTimer timer = Timekeeper.Timer;
        _state = timer.State;
        bool idle = _state == TimerState.Idle;
        Set("timer-other", idle);
        Set("timer-lengths", idle);
        Set("timer-go", !idle);
        Set("timer-more", !idle);
        Set("timer-cancel", !idle);
        Element("timer-go").SetText(_state == TimerState.Paused ? "Resume" : "Pause");
        Element("timer-note").SetText(idle ? string.Empty : $"of {DurationText.InWords(timer.Length / Millisecond)}");
        FillLeft();
    }

    private void FillLeft()
    {
        Element("timer-left").SetText(_state == TimerState.Idle ? string.Empty : DurationText.Left(Timekeeper.Timer.Left(Timekeeper.Milliseconds)));
    }

    private void Set(string id, bool shown)
    {
        if (shown)
        {
            Element(id).Show();
        }
        else
        {
            Element(id).Hide();
        }
    }

    private void OnLength()
    {
        WatchElement lengths = Element("timer-lengths");
        int index = lengths.SelectedIndex;
        lengths.SelectedIndex = -1;
        if (index >= 0 && index < s_lengths.Length)
        {
            Start(s_lengths[index]);
        }
    }

    private void OnEdit()
    {
        WatchElement field = Element("timer-field");
        field.SetText(string.Empty);
        field.Hint = "0:00";
        Element("timer-dialog").Show();
    }

    private void OnTyped()
    {
        string typed = Element("timer-field").GetText();
        if (typed.Length == 0)
        {
            return;
        }

        if (!DurationText.TryRead(typed, out int seconds))
        {
            Notice($"'{typed}' is more than a day: the longest is 24:00:00.");
            return;
        }

        Start(seconds);
    }

    private void Start(int seconds)
    {
        Timekeeper.Timer.Start((long)seconds * Millisecond, Timekeeper.Milliseconds);
        Log($"timer of {DurationText.InWords(seconds)} started");

        // The page is shown from its top, where the time is: the length tapped can be far down its list.
        ((PageElement)Element("timer")).Scroll = 0;
        Open();
    }

    private void OnPause()
    {
        CountdownTimer timer = Timekeeper.Timer;
        if (timer.State == TimerState.Paused)
        {
            timer.Resume(Timekeeper.Milliseconds);
        }
        else
        {
            timer.Pause(Timekeeper.Milliseconds);
        }

        Log($"timer {timer.State}, {DurationText.Left(timer.Left(Timekeeper.Milliseconds))} left");
        Fill();
    }

    private void OnMore()
    {
        Timekeeper.Timer.Add(Minute * Millisecond, Timekeeper.Milliseconds);
        Fill();
    }

    private void OnCancel()
    {
        Timekeeper.Timer.Cancel();
        Log("timer cancelled");
        Fill();
    }
}
