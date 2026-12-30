// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System.Collections.Generic;
using GlieseOS.Sdk;

namespace ClockApp;

/// <summary>The timer: the lengths to start it with, then what is left of it.</summary>
internal sealed class TimerPart : ClockPart
{
    private const int Minute = 60;
    private const int Millisecond = 1000;

    /// <summary>The lengths a tap starts, in seconds.</summary>
    private static readonly int[] s_lengths = [Minute, 3 * Minute, 5 * Minute, 10 * Minute, 15 * Minute, 30 * Minute, 60 * Minute];

    private readonly Element _left = App.Find("timer-left");

    /// <summary>What the page was last filled for, and what it says is left.</summary>
    private TimerState _state;
    private string _shownLeft = string.Empty;

    public override string Title => "Timer";

    public TimerPart()
    {
        App.Find("timer-field").SetKeys(FieldKeys.Duration);
        List<ListRow> rows = [];
        foreach (int length in s_lengths)
        {
            rows.Add(new ListRow(RowIcon.None, LengthText.InWords(length), string.Empty, string.Empty));
        }

        App.Find("timer-lengths").SetRows(rows);
        App.On("start-timer", OnLength);
        App.On("edit-timer", OnEdit);
        App.On("set-timer", OnTyped);
        App.On("pause-timer", OnPause);
        App.On("more-timer", OnMore);
        App.On("cancel-timer", OnCancel);
    }

    public override string Summary()
    {
        TimerInfo timer = Alarms.Timer;
        return timer.State switch
        {
            TimerState.Running => $"{LengthText.Left(timer.Left)} left",
            TimerState.Paused => $"Paused, {LengthText.Left(timer.Left)} left",
            _ => "Not running"
        };
    }

    public override void Open()
    {
        Fill(Alarms.Timer);
        Show("timer");
    }

    public override void Pass()
    {
        TimerInfo timer = Alarms.Timer;
        if (timer.State != _state)
        {
            // It ran out, and rang over the page.
            Fill(timer);
        }
        else if (_state == TimerState.Running)
        {
            FillLeft(timer);
        }
    }

    private void Fill(TimerInfo timer)
    {
        _state = timer.State;
        bool idle = _state == TimerState.Idle;
        SetShown("timer-other", idle);
        SetShown("timer-lengths", idle);
        SetShown("timer-go", !idle);
        SetShown("timer-more", !idle);
        SetShown("timer-cancel", !idle);
        App.Find("timer-go").SetText(_state == TimerState.Paused ? "Resume" : "Pause");
        App.Find("timer-note").SetText(idle ? string.Empty : $"of {LengthText.InWords(timer.Length / Millisecond)}");
        FillLeft(timer);
    }

    private void FillLeft(TimerInfo timer)
    {
        string left = _state == TimerState.Idle ? string.Empty : LengthText.Left(timer.Left);
        if (left != _shownLeft)
        {
            _shownLeft = left;
            _left.SetText(left);
        }
    }

    private static void SetShown(string id, bool shown)
    {
        Element element = App.Find(id);
        if (shown)
        {
            element.Show();
        }
        else
        {
            element.Hide();
        }
    }

    private void OnLength()
    {
        Element lengths = App.Find("timer-lengths");
        int index = lengths.SelectedIndex;
        lengths.SelectedIndex = -1;
        if (index >= 0 && index < s_lengths.Length)
        {
            Start(s_lengths[index]);
        }
    }

    private void OnEdit()
    {
        Element field = App.Find("timer-field");
        field.SetText(string.Empty);
        field.SetHint("0:00");
        App.Find("timer-dialog").Show();
    }

    private void OnTyped()
    {
        string typed = App.Find("timer-field").GetText();
        if (typed.Length == 0)
        {
            return;
        }

        if (!LengthText.TryRead(typed, out int seconds))
        {
            Notice($"'{typed}' is no length for a timer: the minutes, then two digits for the seconds, as 5:00. The longest is 24:00:00.");
            return;
        }

        Start(seconds);
    }

    private void Start(int seconds)
    {
        Alarms.StartTimer(seconds * Millisecond);
        App.Log($"timer of {LengthText.InWords(seconds)} started");

        // The page is shown from its top, where the time is: the length tapped can be far down its list.
        App.Find("timer").ScrollToTop();
        Open();
    }

    private void OnPause()
    {
        if (Alarms.Timer.State == TimerState.Paused)
        {
            Alarms.ResumeTimer();
        }
        else
        {
            Alarms.PauseTimer();
        }

        TimerInfo timer = Alarms.Timer;
        App.Log($"timer {(timer.State == TimerState.Paused ? "paused" : "running")}, {LengthText.Left(timer.Left)} left");
        Fill(timer);
    }

    private void OnMore()
    {
        Alarms.ExtendTimer(Minute * Millisecond);
        Fill(Alarms.Timer);
    }

    private void OnCancel()
    {
        Alarms.CancelTimer();
        App.Log("timer cancelled");
        Fill(Alarms.Timer);
    }
}
