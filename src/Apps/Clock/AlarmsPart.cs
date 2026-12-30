using System;
using System.Collections.Generic;
using Aura.UI.Screens;
using Aura.UI.Touch;
using GlieseOS.Timekeeping;

namespace GlieseOS.Apps.Clock;

/// <summary>The alarms: their list, the page of one, and the page of the days it rings on.</summary>
internal sealed class AlarmsPart : ClockPart
{
    private const int DaysInWeek = 7;

    /// <summary>What the field of a new alarm shows while nothing is typed.</summary>
    private const string TimeHint = "07:00";

    /// <summary>The alarm whose page is shown, null on the list.</summary>
    private Alarm? _alarm;
    private bool _onDays;

    private int MostAlarms => Math.Min(AlarmBook.MaxAlarms, MostRows);

    public override string Title => "Alarms";

    public AlarmsPart(AppHost app) : base(app)
    {
        Element("alarm-field").Keys = FieldKeys.Time;
        app.On("add-alarm", () => AskTime(null));
        app.On("edit-alarm", () => AskTime(_alarm));
        app.On("set-alarm", OnTime);
        app.On("turn-alarm", OnTurn);
        app.On("delete-alarm", OnDelete);
        app.On("deleted-alarm", OnDeleted);
        app.On("edit-days", ShowDays);
        app.On("every-day", () => SetDays(Element("every-day").IsChecked ? AlarmDays.EveryDay : AlarmDays.None));
        for (int i = 0; i < DaysInWeek; i++)
        {
            AlarmDays day = Alarm.DayAt(i);
            app.On($"day-{i}", () => SetDays((_alarm?.Days ?? AlarmDays.None) ^ day));
        }
    }

    public override string Summary()
    {
        DateTime now = SystemClock.Now;
        if (Timekeeper.Alarms.Next(now, out DateTime at) is not Alarm next)
        {
            return Timekeeper.Alarms.Alarms.Count == 0 ? "None" : "All off";
        }

        return SnoozedText(next) ?? $"{Timekeeper.TimeOf(next)}{DayText(at, now)}";
    }

    public override void Open()
    {
        _alarm = null;
        _onDays = false;
        FillList();
        Show("alarms");
    }

    public override bool Back()
    {
        if (_onDays && _alarm is not null)
        {
            ShowAlarm(_alarm);
            return true;
        }

        if (_alarm is not null)
        {
            Open();
            return true;
        }

        return false;
    }

    public override void Refresh()
    {
        if (_alarm is null)
        {
            FillList();
        }
        else if (!_onDays)
        {
            FillAlarm(_alarm);
        }
    }

    private void FillList()
    {
        IReadOnlyList<Alarm> alarms = Timekeeper.Alarms.Alarms;
        List<CardRow> rows = [];
        for (int i = 0; i < alarms.Count; i++)
        {
            Alarm alarm = alarms[i];
            Switch control = new(alarm.On)
            {
                Changed = OnTurnRow
            };
            rows.Add(new CardRow(SnoozedText(alarm) ?? alarm.DaysText(), Timekeeper.TimeOf(alarm), control, OnOpen));
        }

        Element("alarms-card").SetCardRows(rows);
        Element("alarms-none").Text = alarms.Count == 0 ? "No alarm yet." : string.Empty;
    }

    private void OnOpen()
    {
        if (Tapped() is Alarm alarm)
        {
            ShowAlarm(alarm);
        }
    }

    /// <summary>The switch of a row of the list was turned.</summary>
    private void OnTurnRow()
    {
        if (Tapped() is Alarm alarm)
        {
            Turn(alarm, !alarm.On);
            FillList();
        }
    }

    private Alarm? Tapped()
    {
        IReadOnlyList<Alarm> alarms = Timekeeper.Alarms.Alarms;
        int index = Element("alarms-card").SelectedIndex;
        return index >= 0 && index < alarms.Count ? alarms[index] : null;
    }

    private void ShowAlarm(Alarm alarm)
    {
        _alarm = alarm;
        _onDays = false;
        FillAlarm(alarm);
        Show("alarm");
    }

    private void FillAlarm(Alarm alarm)
    {
        Element("alarm-time").Text = Timekeeper.TimeOf(alarm);
        Element("alarm-days").Text = alarm.DaysText();
        Element("alarm-on").IsChecked = alarm.On;

        DateTime now = SystemClock.Now;
        string note = SnoozedText(alarm) is string snoozed ? $"{snoozed}." : "It is off.";
        if (alarm.On && SnoozedText(alarm) is null && alarm.Next(now) is DateTime at)
        {
            // From the minute shown: at 18:42, one of 18:43 rings in a minute.
            DateTime minute = now.Date.AddMinutes((now.Hour * 60) + now.Minute);
            note = $"Rings in {DurationText.InWords((long)(at - minute).TotalSeconds)}.";
        }

        Element("alarm-note").Text = note;
    }

    private void OnTurn()
    {
        if (_alarm is not null)
        {
            Turn(_alarm, Element("alarm-on").IsChecked);
            FillAlarm(_alarm);
        }
    }

    private void Turn(Alarm alarm, bool on)
    {
        alarm.On = on;
        Timekeeper.Ringer.ForgetSnooze(alarm);
        Log($"alarm {Timekeeper.TimeOf(alarm)} {(on ? "on" : "off")}");
    }

    /// <summary>Asks for the time of an alarm, or of a new one.</summary>
    private void AskTime(Alarm? alarm)
    {
        _alarm = alarm;
        ScreenElement field = Element("alarm-field");
        field.Text = string.Empty;
        field.Hint = alarm is null ? TimeHint : ClockText.Digits(alarm.Minutes / 60, alarm.Minutes % 60, true);
        Element("alarm-dialog").Visible = true;
    }

    private void OnTime()
    {
        string typed = Element("alarm-field").Text;
        if (typed.Length == 0)
        {
            return;
        }

        if (!ClockText.TryReadTime(typed, out int minutes))
        {
            Notice($"'{typed}' is not a time: the hours from 0 to 23, then two digits for the minutes, as 18:42.");
            return;
        }

        if (_alarm is not null)
        {
            Timekeeper.Ringer.ForgetSnooze(_alarm);
            Timekeeper.Alarms.SetTime(_alarm, minutes);
        }
        else if (Timekeeper.Alarms.Alarms.Count < MostAlarms)
        {
            _alarm = Timekeeper.Alarms.Add(minutes);
        }

        if (_alarm is null)
        {
            Notice($"There is room for {MostAlarms} alarms. Delete one first.");
            return;
        }

        Log($"alarm {Timekeeper.TimeOf(_alarm)} set");
        ShowAlarm(_alarm);
    }

    private void OnDelete()
    {
        if (_alarm is not null)
        {
            Element("delete-dialog").Text = $"The alarm of {Timekeeper.TimeOf(_alarm)}.";
            Element("delete-dialog").Visible = true;
        }
    }

    private void OnDeleted()
    {
        if (_alarm is not null)
        {
            Timekeeper.Ringer.ForgetSnooze(_alarm);
            Timekeeper.Alarms.Remove(_alarm);
            Log($"alarm {Timekeeper.TimeOf(_alarm)} deleted");
        }

        Open();
    }

    private void ShowDays()
    {
        _onDays = true;
        FillDays();
        Show("days");
    }

    private void SetDays(AlarmDays days)
    {
        if (_alarm is not null)
        {
            _alarm.Days = days;
            Log($"alarm {Timekeeper.TimeOf(_alarm)}: {_alarm.DaysText()}");
        }

        FillDays();
    }

    private void FillDays()
    {
        AlarmDays days = _alarm?.Days ?? AlarmDays.None;
        Element("every-day").IsChecked = days == AlarmDays.EveryDay;
        for (int i = 0; i < DaysInWeek; i++)
        {
            Element($"day-{i}").IsChecked = (days & Alarm.DayAt(i)) != 0;
        }
    }

    /// <summary>When an alarm that was put off rings again, null for one that was not.</summary>
    private static string? SnoozedText(Alarm alarm)
    {
        if (Timekeeper.Ringer.SnoozeLeft(alarm, Timekeeper.Milliseconds) is not long left)
        {
            return null;
        }

        DateTime until = SystemClock.Now.AddMilliseconds(left);
        return $"Snoozed until {ClockText.Time(until.Hour, until.Minute, SystemClock.Counts24)}";
    }

    /// <summary>The day of a time to come, after it: nothing today, then "tomorrow", then the day's name.</summary>
    private static string DayText(DateTime at, DateTime now)
    {
        int days = (at.Date - now.Date).Days;
        return days == 0 ? string.Empty : days == 1 ? " tomorrow" : $" {at.DayOfWeek}";
    }
}
