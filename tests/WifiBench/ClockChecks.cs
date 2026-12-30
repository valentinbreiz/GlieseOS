using System;
using Aura.UI.Touch;
using ClockApp;
using GlieseOS.Timekeeping;

namespace GlieseOS.Tests;

/// <summary>The time and the date set by hand: what the pickers make, what Clock reads of a time, and how the clock writes one.</summary>
internal static class ClockChecks
{
    public static void Run()
    {
        Check.Case("The numbers picked for a time, a date and a length");
        Picks("18:42", FieldKeys.Time, "18:42");
        Picks("9:05", FieldKeys.Time, "09:05");
        Picks("", FieldKeys.Time, "00:00");
        Picks("24:60", FieldKeys.Time, "23:59");
        Picks("noon", FieldKeys.Time, "00:00");
        Picks("26/12/2026", FieldKeys.Date, "26/12/2026");
        Picks("1/2/2027", FieldKeys.Date, "01/02/2027");
        Picks("31/2/2027", FieldKeys.Date, "28/02/2027");
        Picks("31/02/2028", FieldKeys.Date, "29/02/2028");
        Picks("", FieldKeys.Date, "01/01/2000");
        Picks("40/13/2100", FieldKeys.Date, "31/12/2099");
        Picks("0:00", FieldKeys.Duration, "");
        Picks("5:00", FieldKeys.Duration, "5:00");
        Picks("0:45", FieldKeys.Duration, "0:45");
        Picks("1:30:00", FieldKeys.Duration, "1:30:00");
        Picks("24:00:00", FieldKeys.Duration, "23:00:00");
        Check.That(PickedText.CountOf(FieldKeys.Address) == 0 && PickedText.CountOf(FieldKeys.None) == 0, "an address and a text are not picked");

        Check.Case("Times set by hand");
        bool each = true;
        for (int minute = 0; minute < 24 * 60; minute++)
        {
            string text = ClockText.Digits(minute / 60, minute % 60, true);
            each &= Picked(text, FieldKeys.Time) == text && TimeText.TryRead(text, out int read) && read == minute;
        }

        Check.That(each, "each minute of a day is picked and read back");
        Check.That(TimeText.TryRead("9:05", out int early) && early == 545, "'9:05' is a time");
        foreach (string text in (string[])["", ":", "18", "18:", "18:4", "1842", ":42", "24:00", "18:60", "18:42:00", "018:42", "18:042", "-1:30", "1a:20", "0;:20", "18:0;", " 8:20", "18.42"])
        {
            Check.That(!TimeText.TryRead(text, out _), $"'{text}' is no time");
        }

        Check.Case("Dates set by hand");
        each = true;
        DateTime last = new(ClockText.LastYear, 12, 31);
        for (DateTime day = new(ClockText.FirstYear, 1, 1); day <= last; day = day.AddDays(1))
        {
            string text = ClockText.TypedDate(day);
            each &= Picked(text, FieldKeys.Date) == text;
        }

        Check.That(each, "each day of the hundred years is picked");

        Check.Case("Times as the clock writes them");
        Writes(0, 5, "00:05", "12:05 AM");
        Writes(9, 41, "09:41", "9:41 AM");
        Writes(12, 0, "12:00", "12:00 PM");
        Writes(23, 59, "23:59", "11:59 PM");
        Check.That(ClockText.Offset(0) == "UTC" && ClockText.Offset(60) == "UTC+01:00" && ClockText.Offset(-210) == "UTC-03:30" && ClockText.Offset(765) == "UTC+12:45", "differences with UTC");
        each = true;
        for (int minute = 0; minute < TimeText.MinutesInDay; minute++)
        {
            each &= TimeText.Write(minute, true) == ClockText.Time(minute / 60, minute % 60, true) && TimeText.Write(minute, false) == ClockText.Time(minute / 60, minute % 60, false);
        }

        for (int offset = -720; offset <= 840; offset += 15)
        {
            each &= TimeText.Offset(offset) == ClockText.Offset(offset);
        }

        Check.That(each, "Clock writes them as the system does");
    }

    private static string Picked(string text, FieldKeys keys)
    {
        return PickedText.Write(keys, PickedText.Read(keys, text));
    }

    private static void Picks(string text, FieldKeys keys, string expected)
    {
        string picked = Picked(text, keys);
        Check.That(picked == expected, $"'{text}' picks '{expected}', here '{picked}'");
    }

    private static void Writes(int hour, int minute, string clock24, string clock12)
    {
        Check.That(ClockText.Time(hour, minute, true) == clock24 && ClockText.Time(hour, minute, false) == clock12, $"{clock24} is {clock12}");
    }
}
