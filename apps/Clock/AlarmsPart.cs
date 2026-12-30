// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;
using System.Collections.Generic;
using System.Text;
using GlieseOS.Sdk;

namespace ClockApp;

/// <summary>The alarms: their list, the page of one, and the page of the days it rings on.</summary>
internal sealed class AlarmsPart : ClockPart
{
    private const int DaysInWeek = 7;
    private const uint MillisecondsInMinute = 60 * 1000;
    private const WeekDays Weekdays = WeekDays.Monday | WeekDays.Tuesday | WeekDays.Wednesday | WeekDays.Thursday | WeekDays.Friday;
    private const WeekDays Weekend = WeekDays.Saturday | WeekDays.Sunday;
    private const WeekDays EveryDay = Weekdays | Weekend;

    /// <summary>The time a new alarm's field shows while nothing is typed: 7:00.</summary>
    private const int TimeHint = 7 * 60;

    /// <summary>The names of the days, from Monday as in <see cref="WeekDays"/>.</summary>
    private static readonly string[] s_days = ["Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday"];

    /// <summary>The alarm whose page is shown, 0 on the list.</summary>
    private uint _alarm;
    private bool _onDays;

    /// <summary>What the page shown was last filled with.</summary>
    private string _filled = string.Empty;

    private static int MostAlarms => Math.Min(Alarms.Most, MostRows);

    public override string Title => "Alarms";

    public AlarmsPart()
    {
        App.Find("alarm-field").SetKeys(FieldKeys.Time);
        App.On("add-alarm", () => AskTime(0));
        App.On("edit-alarm", () => AskTime(_alarm));
        App.On("set-alarm", OnTime);
        App.On("open-alarm", OnOpen);
        App.On("turn-listed-alarm", OnTurnListed);
        App.On("turn-alarm", OnTurn);
        App.On("delete-alarm", OnDelete);
        App.On("deleted-alarm", OnDeleted);
        App.On("edit-days", ShowDays);
        App.On("every-day", () => SetDays(App.Find("every-day").Checked ? EveryDay : default));
        for (int i = 0; i < DaysInWeek; i++)
        {
            WeekDays day = DayAt(i);
            App.On($"day-{i}", () => SetDays((Find(_alarm)?.Days ?? default) ^ day));
        }
    }

    public override string Summary()
    {
        AlarmInfo[] alarms = Alarms.All();
        int next = -1;
        for (int i = 0; i < alarms.Length; i++)
        {
            if (RingsIn(alarms[i]) > 0 && (next < 0 || RingsIn(alarms[i]) < RingsIn(alarms[next])))
            {
                next = i;
            }
        }

        if (next < 0)
        {
            return alarms.Length == 0 ? "None" : "All off";
        }

        return SnoozedText(alarms[next]) ?? $"{TimeText.Write((int)alarms[next].Minutes)}{DayText(alarms[next])}";
    }

    public override void Open()
    {
        _alarm = 0;
        _onDays = false;
        _filled = string.Empty;
        FillList();
        Show("alarms");
    }

    public override bool Back()
    {
        if (_onDays)
        {
            ShowAlarm(_alarm);
            return true;
        }

        if (_alarm != 0)
        {
            Open();
            return true;
        }

        return false;
    }

    public override void Pass()
    {
        if (_alarm == 0)
        {
            FillList();
        }
        else if (!_onDays)
        {
            FillAlarm();
        }
    }

    private void FillList()
    {
        AlarmInfo[] alarms = Alarms.All();
        List<CardRow> rows = [];
        StringBuilder filled = new("list");
        foreach (AlarmInfo alarm in alarms)
        {
            CardRow row = new(SnoozedText(alarm) ?? DaysText(alarm.Days), TimeText.Write((int)alarm.Minutes), alarm.Enabled ? RowSwitch.On : RowSwitch.Off);
            rows.Add(row);
            filled.Append('|').Append(row.Title).Append('|').Append(row.Value).Append(alarm.Enabled ? "|on" : "|off");
        }

        if (Changed(filled.ToString()))
        {
            App.Find("alarms-card").SetCardRows(rows, "open-alarm", "turn-listed-alarm");
            App.Find("alarms-none").SetText(alarms.Length == 0 ? "No alarm yet." : string.Empty);
        }
    }

    private void OnOpen()
    {
        if (Tapped() is AlarmInfo alarm)
        {
            ShowAlarm(alarm.Id);
        }
    }

    /// <summary>The switch of a row of the list was turned.</summary>
    private void OnTurnListed()
    {
        if (Tapped() is AlarmInfo alarm)
        {
            Turn(alarm, !alarm.Enabled);
            FillList();
        }
    }

    private static AlarmInfo? Tapped()
    {
        AlarmInfo[] alarms = Alarms.All();
        int index = App.Find("alarms-card").SelectedIndex;
        return index >= 0 && index < alarms.Length ? alarms[index] : null;
    }

    private static AlarmInfo? Find(uint id)
    {
        foreach (AlarmInfo alarm in Alarms.All())
        {
            if (alarm.Id == id)
            {
                return alarm;
            }
        }

        return null;
    }

    private void ShowAlarm(uint id)
    {
        _alarm = id;
        _onDays = false;
        _filled = string.Empty;
        FillAlarm();
        Show("alarm");
    }

    private void FillAlarm()
    {
        if (Find(_alarm) is not AlarmInfo alarm)
        {
            return;
        }

        string time = TimeText.Write((int)alarm.Minutes);
        string days = DaysText(alarm.Days);
        string note = SnoozedText(alarm) is string snoozed ? $"{snoozed}."
            : alarm.Enabled ? $"Rings in {LengthText.InWords(alarm.RingsIn * 60)}."
            : "It is off.";
        if (Changed($"alarm|{time}|{days}|{note}"))
        {
            App.Find("alarm-time").SetText(time);
            App.Find("alarm-days").SetText(days);
            Element on = App.Find("alarm-on");
            on.Checked = alarm.Enabled;
            App.Find("alarm-note").SetText(note);
        }
    }

    /// <summary>Whether the page has to be filled: it says something else than when it last was.</summary>
    private bool Changed(string filled)
    {
        bool changed = filled != _filled;
        _filled = filled;
        return changed;
    }

    private void OnTurn()
    {
        if (Find(_alarm) is AlarmInfo alarm)
        {
            Turn(alarm, App.Find("alarm-on").Checked);
            FillAlarm();
        }
    }

    private static void Turn(AlarmInfo alarm, bool on)
    {
        Alarms.SetEnabled(alarm.Id, on);
        App.Log($"alarm {TimeText.Write((int)alarm.Minutes)} {(on ? "on" : "off")}");
    }

    /// <summary>Asks for the time of an alarm, or of a new one for 0.</summary>
    private void AskTime(uint id)
    {
        _alarm = id;
        Element field = App.Find("alarm-field");
        field.SetText(string.Empty);
        field.SetHint(TimeText.Write((int)(Find(id)?.Minutes ?? TimeHint), true));
        App.Find("alarm-dialog").Show();
    }

    private void OnTime()
    {
        string typed = App.Find("alarm-field").GetText();
        if (typed.Length == 0)
        {
            return;
        }

        if (!TimeText.TryRead(typed, out int minutes))
        {
            Notice($"'{typed}' is not a time: the hours from 0 to 23, then two digits for the minutes, as 18:42.");
            return;
        }

        uint id = _alarm;
        if (id != 0)
        {
            Alarms.SetTime(id, minutes);
        }
        else if (Alarms.All().Length < MostAlarms)
        {
            id = Alarms.Add(minutes);
        }

        if (id == 0)
        {
            Notice($"There is room for {MostAlarms} alarms. Delete one first.");
            return;
        }

        App.Log($"alarm {TimeText.Write(minutes)} set");
        ShowAlarm(id);
    }

    private void OnDelete()
    {
        if (Find(_alarm) is AlarmInfo alarm)
        {
            Element dialog = App.Find("delete-dialog");
            dialog.SetText($"The alarm of {TimeText.Write((int)alarm.Minutes)}.");
            dialog.Show();
        }
    }

    private void OnDeleted()
    {
        if (Find(_alarm) is AlarmInfo alarm)
        {
            Alarms.Remove(alarm.Id);
            App.Log($"alarm {TimeText.Write((int)alarm.Minutes)} deleted");
        }

        Open();
    }

    private void ShowDays()
    {
        _onDays = true;
        FillDays();
        Show("days");
    }

    private void SetDays(WeekDays days)
    {
        Alarms.SetDays(_alarm, days);
        if (Find(_alarm) is AlarmInfo alarm)
        {
            App.Log($"alarm {TimeText.Write((int)alarm.Minutes)}: {DaysText(alarm.Days)}");
        }

        FillDays();
    }

    private void FillDays()
    {
        WeekDays days = Find(_alarm)?.Days ?? default;
        Element every = App.Find("every-day");
        every.Checked = days == EveryDay;
        for (int i = 0; i < DaysInWeek; i++)
        {
            Element day = App.Find($"day-{i}");
            day.Checked = (days & DayAt(i)) != 0;
        }
    }

    /// <summary>A day by its place in the week, Monday being 0.</summary>
    private static WeekDays DayAt(int index)
    {
        return (WeekDays)(1 << index);
    }

    /// <summary>The days as text: "Once", "Every day", "Weekdays", "Weekends", "Mon, Wed, Fri".</summary>
    private static string DaysText(WeekDays days)
    {
        switch (days)
        {
            case 0:
                return "Once";
            case EveryDay:
                return "Every day";
            case Weekdays:
                return "Weekdays";
            case Weekend:
                return "Weekends";
        }

        List<string> names = [];
        for (int i = 0; i < DaysInWeek; i++)
        {
            if ((days & DayAt(i)) != 0)
            {
                names.Add(s_days[i].Substring(0, 3));
            }
        }

        return string.Join(", ", names);
    }

    /// <summary>How long until an alarm rings, put off or not, in milliseconds. 0 for one that will not.</summary>
    private static uint RingsIn(AlarmInfo alarm)
    {
        return alarm.Snoozed > 0 ? alarm.Snoozed : alarm.RingsIn * MillisecondsInMinute;
    }

    /// <summary>When an alarm that was put off rings again, null for one that was not.</summary>
    private static string? SnoozedText(AlarmInfo alarm)
    {
        if (alarm.Snoozed == 0)
        {
            return null;
        }

        LocalTime now = Phone.Time;
        uint seconds = (((now.Hour * 60) + now.Minute) * 60) + now.Second + (alarm.Snoozed / 1000);
        return $"Snoozed until {TimeText.Write((int)(seconds / 60) % TimeText.MinutesInDay)}";
    }

    /// <summary>The day an alarm rings, after its time: nothing today, then "tomorrow", then the day's name.</summary>
    private static string DayText(AlarmInfo alarm)
    {
        LocalTime now = Phone.Time;
        int days = (int)((now.Hour * 60) + now.Minute + alarm.RingsIn) / TimeText.MinutesInDay;

        // The system's week starts on Sunday.
        return days == 0 ? string.Empty : days == 1 ? " tomorrow" : $" {s_days[((int)now.Weekday + days + DaysInWeek - 1) % DaysInWeek]}";
    }
}
