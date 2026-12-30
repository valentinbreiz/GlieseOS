using System;
using System.Collections.Generic;
using Aura.UI.Touch;
using ClockApp;
using GlieseOS.Timekeeping;

namespace GlieseOS.Tests;

/// <summary>What Clock stands on: the alarms, the timer, the stopwatch, the cities, and the lengths of time that are typed and written.</summary>
internal static class TimekeepingChecks
{
    private const long Second = 1000;
    private const long Minute = 60 * Second;
    private const int LastYear = 2030;

    /// <summary>The time zone of each city in the time zone database.</summary>
    private static readonly Dictionary<string, string> s_zones = new()
    {
        ["Adelaide"] = "Australia/Adelaide",
        ["Anchorage"] = "America/Anchorage",
        ["Athens"] = "Europe/Athens",
        ["Auckland"] = "Pacific/Auckland",
        ["Bangkok"] = "Asia/Bangkok",
        ["Beijing"] = "Asia/Shanghai",
        ["Berlin"] = "Europe/Berlin",
        ["Bogot\u00E1"] = "America/Bogota",
        ["Brisbane"] = "Australia/Brisbane",
        ["Brussels"] = "Europe/Brussels",
        ["Buenos Aires"] = "America/Argentina/Buenos_Aires",
        ["Chicago"] = "America/Chicago",
        ["Delhi"] = "Asia/Kolkata",
        ["Denver"] = "America/Denver",
        ["Dhaka"] = "Asia/Dhaka",
        ["Dubai"] = "Asia/Dubai",
        ["Geneva"] = "Europe/Zurich",
        ["Halifax"] = "America/Halifax",
        ["Helsinki"] = "Europe/Helsinki",
        ["Hong Kong"] = "Asia/Hong_Kong",
        ["Honolulu"] = "Pacific/Honolulu",
        ["Istanbul"] = "Europe/Istanbul",
        ["Jakarta"] = "Asia/Jakarta",
        ["Johannesburg"] = "Africa/Johannesburg",
        ["Karachi"] = "Asia/Karachi",
        ["Kathmandu"] = "Asia/Kathmandu",
        ["Lagos"] = "Africa/Lagos",
        ["Lima"] = "America/Lima",
        ["Lisbon"] = "Europe/Lisbon",
        ["London"] = "Europe/London",
        ["Los Angeles"] = "America/Los_Angeles",
        ["Madrid"] = "Europe/Madrid",
        ["Mexico City"] = "America/Mexico_City",
        ["Montr\u00E9al"] = "America/Toronto",
        ["Moscow"] = "Europe/Moscow",
        ["Nairobi"] = "Africa/Nairobi",
        ["New York"] = "America/New_York",
        ["Noum\u00E9a"] = "Pacific/Noumea",
        ["Paris"] = "Europe/Paris",
        ["Perth"] = "Australia/Perth",
        ["Phoenix"] = "America/Phoenix",
        ["Reykjavik"] = "Atlantic/Reykjavik",
        ["Rome"] = "Europe/Rome",
        ["S\u00E3o Paulo"] = "America/Sao_Paulo",
        ["Seoul"] = "Asia/Seoul",
        ["Singapore"] = "Asia/Singapore",
        ["Stockholm"] = "Europe/Stockholm",
        ["Sydney"] = "Australia/Sydney",
        ["Tahiti"] = "Pacific/Tahiti",
        ["Tokyo"] = "Asia/Tokyo",
        ["Toronto"] = "America/Toronto"
    };

    public static void Run()
    {
        Cities();
        Alarms();
        LateAlarms();
        Ringing();
        Timer();
        Laps();
        Lengths();
    }

    private static void Cities()
    {
        Check.Case($"The cities' times beside the time zone database's, each half hour from 2026 to {LastYear}");
        string before = string.Empty;
        foreach (WorldCity city in WorldClock.All)
        {
            TimeZoneInfo zone = TimeZoneInfo.FindSystemTimeZoneById(s_zones[city.Name]);
            string? wrong = null;
            for (DateTime utc = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc); utc.Year <= LastYear && wrong is null; utc = utc.AddMinutes(30))
            {
                int expected = (int)zone.GetUtcOffset(utc).TotalMinutes;
                wrong = city.OffsetAt(utc) == expected ? null : $"{utc:u}: {expected} minutes from UTC, here {city.OffsetAt(utc)}";
            }

            Check.Null(wrong, city.Name);
            Check.That(string.Compare(before, city.Name, StringComparison.InvariantCulture) < 0, $"{city.Name} is in its place");
            before = city.Name;
        }

        WorldClock world = new();
        Check.That(world.Chosen.Count == 3 && world.Others().Count == WorldClock.All.Count - 3, "three cities at the start, the others to choose");
        WorldCity first = world.Others()[0];
        world.Add(first);
        world.Add(first);
        Check.That(world.Chosen.Count == 4 && !world.Others().Contains(first), "a city is chosen once");
        world.Remove(first);
        Check.That(world.Chosen.Count == 3 && world.Others()[0] == first, "and given back to its place");
        world.Choose(["Tokyo", "Atlantis", "Lima", "Tokyo"]);
        Check.That(world.Chosen.Count == 2 && world.Chosen[0].Name == "Tokyo" && world.Chosen[1].Name == "Lima", "taken up again by their names, in their order");
        world.Choose([string.Empty]);
        Check.That(world.Chosen.Count == 0, "none, when there was none");
    }

    private static void Alarms()
    {
        Check.Case("When an alarm rings next");

        // The 26th of December 2026 is a Saturday.
        DateTime now = new(2026, 12, 26, 18, 42, 30);
        Alarm alarm = new(7 * 60);
        Check.Equal(new DateTime(2026, 12, 27, 7, 0, 0), alarm.Next(now), "a time that is over today is tomorrow's");
        Check.Equal(new DateTime(2026, 12, 26, 18, 43, 0), new Alarm((18 * 60) + 43).Next(now), "the next minute");
        Check.Equal(new DateTime(2026, 12, 27, 18, 42, 0), new Alarm((18 * 60) + 42).Next(now), "the minute that has begun is over");
        alarm.Days = AlarmDays.Weekdays;
        Check.Equal(new DateTime(2026, 12, 28, 7, 0, 0), alarm.Next(now), "on weekdays, after Saturday comes Monday");
        alarm.Days = AlarmDays.Saturday;
        Check.Equal(new DateTime(2027, 1, 2, 7, 0, 0), alarm.Next(now), "on Saturdays, the next is in a week");
        alarm.On = false;
        Check.Equal(null, alarm.Next(now), "none when it is off");
        alarm = new Alarm(7 * 60);
        Check.That(alarm.RingsAt(new DateTime(2026, 12, 27, 7, 0, 0)), "it rings at its time");
        alarm.On = false;
        Check.That(!alarm.RingsAt(new DateTime(2026, 12, 27, 7, 0, 0)), "and does not when it is off");

        for (int i = 0; i < 7; i++)
        {
            DateTime day = new(2026, 12, 21 + i);
            alarm = new Alarm(0) { Days = Alarm.DayAt(i) };
            Check.That(alarm.RingsAt(day) && !alarm.RingsAt(day.AddDays(1)) && !alarm.RingsAt(day.AddMinutes(1)), $"{day.DayOfWeek} alone");
        }

        Check.Case("The alarms as a clock goes on");
        AlarmBook book = new();
        List<Alarm> ringing = [];
        Alarm? late = book.Add(23 * 60);
        Alarm? early = book.Add(7 * 60);
        Check.That(early is not null && late is not null && book.Alarms[0] == early && book.Alarms[1] == late, "they are in the order of their times");
        Check.That(book.Next(now, out DateTime at) == late && at == new DateTime(2026, 12, 26, 23, 0, 0), "the next one");
        if (early is null || late is null)
        {
            return;
        }

        early.Days = AlarmDays.EveryDay;
        List<string> rang = [];
        for (DateTime clock = now; clock < now.AddDays(3); clock = clock.AddSeconds(7))
        {
            ringing.Clear();
            book.Check(clock, ringing);
            foreach (Alarm one in ringing)
            {
                rang.Add($"{clock.Day} {clock.Hour}:{clock.Minute}");
            }
        }

        Check.Equal("26 23:0, 27 7:0, 27 23:0, 28 7:0, 28 23:0, 29 7:0", string.Join(", ", rang), "each rings once in its minute, for three days");

        book.SetTime(early, (23 * 60) + 30);
        Check.That(book.Alarms[1] == early && early.Days == AlarmDays.EveryDay, "another time gives it another place, and leaves its days");
        early.On = false;
        book.SetTime(early, 6 * 60);
        Check.That(early.On && book.Alarms[0] == early, "and turns it on");
        book.Remove(early);
        Check.That(book.Alarms.Count == 1 && book.Find(early.Id) is null && book.Find(late.Id) == late, "one that is deleted is gone, and the other keeps its id");
        Check.That(book.Add(60)?.Id is int id && id != early.Id && id != late.Id, "an id is not given twice");
        while (book.Alarms.Count < AlarmBook.MaxAlarms)
        {
            book.Add(60);
        }

        Check.That(book.Add(60) is null && book.Alarms.Count == AlarmBook.MaxAlarms, "no more than there can be");
    }

    private static void LateAlarms()
    {
        Check.Case("A clock that jumps");
        DateTime now = new(2026, 12, 26, 6, 58, 0);
        Check.That(RingsAfter(now, now.AddMinutes(2)) == 1, "to the alarm's minute");
        Check.That(RingsAfter(now, now.AddMinutes(9)) == 1, "nine minutes, the kernel having waited: the alarm is late and rings");
        Check.That(RingsAfter(now, now.AddMinutes(10)) == 1 && RingsAfter(now, now.AddMinutes(11)) == 0, "more than ten: the clock was set, and what it went over does not ring");
        Check.That(RingsAfter(new DateTime(2018, 12, 31), new DateTime(2026, 12, 26, 7, 0, 30)) == 1, "from 2018 to the alarm's minute");
        Check.That(RingsAfter(new DateTime(2018, 12, 31), new DateTime(2026, 12, 26, 7, 1, 0)) == 0, "from 2018 to the minute after");
        Check.That(RingsAfter(now.AddMinutes(2), now, now.AddMinutes(2)) == 1, "back two minutes, then on: it does not ring twice");
        Check.That(RingsAfter(now.AddMinutes(2), now.AddMinutes(2).AddDays(1)) == 2, "the next day it rings again");

        AlarmBook book = new();
        List<Alarm> ringing = [];
        book.Check(now, ringing);
        book.Add((6 * 60) + 58);
        book.Check(now.AddSeconds(30), ringing);
        Check.That(ringing.Count == 0, "one that is set for the minute that has begun waits for the next day");
    }

    /// <summary>How many times an alarm of 7:00 rings on a clock that shows those times.</summary>
    private static int RingsAfter(params DateTime[] times)
    {
        AlarmBook book = new();
        Alarm? alarm = book.Add(7 * 60);
        List<Alarm> ringing = [];
        foreach (DateTime time in times)
        {
            book.Check(time, ringing);
        }

        return alarm is null ? -1 : ringing.Count;
    }

    private static void Ringing()
    {
        Check.Case("What rings, one at a time");
        Ringer ringer = new();
        Alarm once = new(7 * 60);
        Alarm daily = new(7 * 60) { Days = AlarmDays.EveryDay };
        Check.That(ringer.Current is null, "nothing at the start");
        ringer.Stop();
        ringer.Snooze(0);
        ringer.Add(once);
        ringer.Add(once);
        ringer.Add(daily);
        ringer.Add(5 * Minute);
        Check.That(ringer.Current?.Alarm == once && once.On, "the first to ring, which is on until it is stopped");
        ringer.Stop();
        Check.That(!once.On && ringer.Current?.Alarm == daily, "stopped, it is off, and the next rings: the first did not ring twice");
        ringer.Snooze(1000);
        Check.That(ringer.Current?.TimerLength == 5 * Minute && ringer.SnoozeLeft(daily, 1000) == 10 * Minute, "put off, it leaves its place to the timer");
        ringer.Snooze(2000);
        Check.That(ringer.Current is null, "a timer cannot be put off: it stops");
        ringer.Check(1000 + (10 * Minute) - 1);
        Check.That(ringer.Current is null, "ten minutes are not over");
        ringer.Check(1000 + (10 * Minute));
        Check.That(ringer.Current?.Alarm == daily && ringer.SnoozeLeft(daily, 0) is null, "once they are, it rings again");
        ringer.Stop();
        Check.That(daily.On && ringer.Current is null, "one that rings every day stays on");

        ringer.Add(daily);
        ringer.Snooze(0);
        ringer.ForgetSnooze(daily);
        ringer.Check(60 * Minute);
        Check.That(ringer.Current is null, "one that was put off, then turned off, does not ring again");
        ringer.Add(once);
        ringer.Snooze(0);
        ringer.Add(once);
        ringer.Stop();
        ringer.Check(60 * Minute);
        Check.That(ringer.Current is null, "one put off that rings at its time meanwhile rings once");
        ringer.Add(daily);
        ringer.Snooze(0);
        ringer.Add(once);
        ringer.Clear();
        ringer.Check(60 * Minute);
        Check.That(ringer.Current is null, "cleared, nothing rings, nor what was put off");
    }

    private static void Timer()
    {
        Check.Case("The timer");
        CountdownTimer timer = new();
        timer.Pause(0);
        timer.Resume(0);
        timer.Add(Minute, 0);
        Check.That(timer.State == TimerState.Idle && timer.Left(5) == 0 && !timer.TakeEnd(5), "it does nothing until it has a length");
        timer.Start(5 * Minute, 100);
        Check.That(timer.State == TimerState.Running && timer.Left(100 + Second) == (5 * Minute) - Second, "it runs");
        timer.Pause(100 + Minute);
        Check.That(timer.State == TimerState.Paused && timer.Left(100 + (60 * Minute)) == 4 * Minute && !timer.TakeEnd(100 + (60 * Minute)), "paused, it waits");
        timer.Add(Minute, 60 * Minute);
        Check.That(timer.Left(60 * Minute) == 5 * Minute && timer.Length == 6 * Minute, "a minute more while it waits");
        timer.Resume(60 * Minute);
        timer.Add(Minute, 61 * Minute);
        Check.That(timer.Left(61 * Minute) == 5 * Minute && timer.Length == 7 * Minute, "and while it runs");
        Check.That(!timer.TakeEnd((66 * Minute) - 1) && timer.TakeEnd(66 * Minute) && !timer.TakeEnd(66 * Minute), "its end is said once");
        Check.That(timer.State == TimerState.Idle && timer.Length == 7 * Minute, "it is idle then, and its length is known");
        timer.Start(48 * 60 * Minute, 0);
        timer.Add(Minute, 0);
        Check.That(timer.Left(0) == CountdownTimer.MaxLength, "a day at most");
        timer.Cancel();
        Check.That(timer.State == TimerState.Idle && !timer.TakeEnd(long.MaxValue), "cancelled, it does not end");
    }

    private static void Laps()
    {
        Check.Case("The stopwatch");
        LapTimer watch = new();
        Check.That(!watch.Lap(10) && watch.Elapsed(10) == 0, "at 0, with no lap to end");
        watch.Start(1000);
        watch.Start(1500);
        Check.That(watch.Elapsed(3000) == 2000 && watch.Lap(3000) && watch.Lap(4500), "it runs, started once");
        watch.Stop(5000);
        watch.Stop(9000);
        Check.That(watch.Elapsed(9000) == 4000 && !watch.Lap(9000), "stopped, it stays, and ends no lap");
        watch.Start(20000);
        Check.That(watch.Elapsed(21000) == 5000 && watch.Lap(21000), "started again, it goes on from there");
        Check.That(watch.LapLength(0) == 2000 && watch.LapLength(1) == 1500 && watch.LapLength(2) == 1500 && watch.Laps[2] == 5000, "the laps' lengths");
        while (watch.Laps.Count < LapTimer.MaxLaps)
        {
            watch.Lap(22000);
        }

        Check.That(!watch.Lap(22000), "no more laps than it keeps");
        watch.Reset();
        Check.That(!watch.Running && watch.Elapsed(30000) == 0 && watch.Laps.Count == 0, "back at 0");
        watch.Start(uint.MaxValue - 999);
        Check.That(watch.Elapsed(4000) == 5000, "the time since the system started wraps under it");
        LapTimer again = new();
        again.Restore(true, 1000, 500, [200, 450]);
        Check.That(again.Running && again.Elapsed(3000) == 2500 && again.LapLength(1) == 250, "taken up again, it had gone on");
    }

    private static void Lengths()
    {
        Check.Case("Lengths of time, typed and written");
        Types("5", "0:05");
        Types("45", "0:45");
        Types("500", "5:00");
        Types("5z", "5:00");
        Types("0z500", "5:00");
        Types("13000", "1:30:00");
        Types("1234567", "12:34:56");
        Types("12345z", "1:23:45");
        Types("500<", "0:50");
        Types("500<<<<", "");
        Types("13000<", "13:00");
        string kept = KeyedText.Erase("18:42", FieldKeys.Time);
        Check.Equal("18:4", kept, "a time loses its last character");
        Check.Equal(string.Empty, KeyedText.Erase(string.Empty, FieldKeys.Duration), "nothing loses nothing");

        Reads("5:00", 300);
        Reads("0:90", 90);
        Reads("1:30:00", 5400);
        Reads("24:00:00", 86400);
        foreach (string text in (string[])["", "5", "0:00", "24:00:01", "99:99:99", "1:2:3:4", "5:", ":30", "1:000", "a:10", "1:-1", "1:+1", "1: 1"])
        {
            Check.That(!LengthText.TryRead(text, out _), $"'{text}' is no length");
        }

        Check.That(LengthText.Left(300000) == "5:00" && LengthText.Left(299001) == "5:00" && LengthText.Left(299000) == "4:59" && LengthText.Left(1) == "0:01" && LengthText.Left(0) == "0:00" && LengthText.Left(5400000) == "1:30:00", "what is left: a second that has started is whole");
        Check.That(LengthText.Elapsed(0) == "0:00.00" && LengthText.Elapsed(12349) == "0:12.34" && LengthText.Elapsed(3599999) == "59:59.99" && LengthText.Elapsed(3723450) == "1:02:03", "what was counted, whole hundredths");
        Check.That(LengthText.InWords(45) == "45 s" && LengthText.InWords(300) == "5 min" && LengthText.InWords(90) == "1 min 30 s" && LengthText.InWords(5400) == "1 h 30 min" && LengthText.InWords(7200) == "2 h" && LengthText.InWords(86400) == "1 day" && LengthText.InWords(183600) == "2 days 3 h", "in words");
        bool same = true;
        for (long seconds = 1; seconds < 24 * 60 * 60; seconds++)
        {
            same &= DurationText.InWords(seconds) == LengthText.InWords(seconds);
        }

        Check.That(same, "what rings says a length as the app that set it does");
    }

    private static void Types(string keys, string expected)
    {
        string text = string.Empty;
        foreach (char key in keys)
        {
            text = key == '<' ? KeyedText.Erase(text, FieldKeys.Duration) : KeyedText.Add(text, key, FieldKeys.Duration);
        }

        Check.That(text == expected, $"'{keys}' types '{expected}', here '{text}'");
    }

    private static void Reads(string text, int expected)
    {
        Check.That(LengthText.TryRead(text, out int seconds) && seconds == expected, $"'{text}' is {expected} seconds");
    }
}
