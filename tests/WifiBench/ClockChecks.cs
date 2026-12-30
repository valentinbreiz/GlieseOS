using System;
using Aura.UI.Touch;
using GlieseOS.Timekeeping;

namespace GlieseOS.Tests;

/// <summary>The time and the date typed by hand: what the keys make, what is read of it, and how the clock writes a time.</summary>
internal static class ClockChecks
{
    public static void Run()
    {
        Check.Case("What the keys of a time and of a date type");
        Types("1842", FieldKeys.Time, "18:42");
        Types("18:42", FieldKeys.Time, "18:42");
        Types("0905", FieldKeys.Time, "09:05");
        Types("942", FieldKeys.Time, "9:42");
        Types("9:05", FieldKeys.Time, "9:05");
        Types("2359", FieldKeys.Time, "23:59");
        Types("245", FieldKeys.Time, "2:45");
        Types("1867", FieldKeys.Time, "18:6");
        Types("18425", FieldKeys.Time, "18:42");
        Types(":18::42:", FieldKeys.Time, "18:42");
        Types("26122026", FieldKeys.Date, "26/12/2026");
        Types("1/2/2027", FieldKeys.Date, "1/2/2027");
        Types("3122027", FieldKeys.Date, "31/2/2027");
        Types("452026", FieldKeys.Date, "4/5/2026");
        Types("2612/2026", FieldKeys.Date, "26/12/2026");
        Types("//26122026/9", FieldKeys.Date, "26/12/2026");
        Types("26122100", FieldKeys.Date, "26/12/210");
        Types("192.168.1.42", FieldKeys.Address, "192.168.1.42");
        Types("255.255.255.2551", FieldKeys.Address, "255.255.255.255");

        Check.Case("Times typed by hand");
        bool each = true;
        for (int minute = 0; minute < 24 * 60; minute++)
        {
            string text = ClockText.Digits(minute / 60, minute % 60, true);
            each &= Typed(text.Replace(":", string.Empty), FieldKeys.Time) == text && ClockText.TryReadTime(text, out int read) && read == minute;
        }

        Check.That(each, "each minute of a day is typed with four digits and read back");
        Check.That(ClockText.TryReadTime("9:05", out int early) && early == 545, "'9:05' is a time");
        foreach (string text in (string[])["", ":", "18", "18:", "18:4", "1842", ":42", "24:00", "18:60", "18:42:00", "018:42", "18:042", "-1:30", "1a:20", "0;:20", "18:0;", " 8:20", "18.42"])
        {
            Check.That(!ClockText.TryReadTime(text, out _), $"'{text}' is no time");
        }

        Check.Case("Dates typed by hand");
        each = true;
        DateTime last = new(ClockText.LastYear, 12, 31);
        for (DateTime day = new(ClockText.FirstYear, 1, 1); day <= last; day = day.AddDays(1))
        {
            string text = ClockText.TypedDate(day);
            each &= Typed(text.Replace("/", string.Empty), FieldKeys.Date) == text && ClockText.TryReadDate(text, out DateTime read) && read == day;
        }

        Check.That(each, "each day of the hundred years is typed with eight digits and read back");
        Check.That(ClockText.TryReadDate("1/2/2027", out DateTime first) && first == new DateTime(2027, 2, 1), "'1/2/2027' is the first of February");
        Check.That(ClockText.TryReadDate("29/02/2028", out _), "2028 has a 29 February");
        foreach (string text in (string[])["", "/", "//", "26", "26/12", "26/12/", "26/12/26", "26/12/1999", "26/12/2100", "0/12/2026", "32/12/2026", "26/0/2026", "26/13/2026", "29/02/2027", "31/04/2026", "26/12/2026/", "26-12-2026", "2026/12/26", "2 /12/2026"])
        {
            Check.That(!ClockText.TryReadDate(text, out _), $"'{text}' is no date");
        }

        Check.Case("Times as the clock writes them");
        Writes(0, 5, "00:05", "12:05 AM");
        Writes(9, 41, "09:41", "9:41 AM");
        Writes(12, 0, "12:00", "12:00 PM");
        Writes(23, 59, "23:59", "11:59 PM");
        Check.That(ClockText.Offset(0) == "UTC" && ClockText.Offset(60) == "UTC+01:00" && ClockText.Offset(-210) == "UTC-03:30" && ClockText.Offset(765) == "UTC+12:45", "differences with UTC");
    }

    private static string Typed(string typed, FieldKeys keys)
    {
        string text = string.Empty;
        foreach (char key in typed)
        {
            text = KeyedText.Add(text, key, keys);
        }

        return text;
    }

    private static void Types(string typed, FieldKeys keys, string expected)
    {
        string text = Typed(typed, keys);
        Check.That(text == expected, $"'{typed}' types '{expected}', here '{text}'");
    }

    private static void Writes(int hour, int minute, string clock24, string clock12)
    {
        Check.That(ClockText.Time(hour, minute, true) == clock24 && ClockText.Time(hour, minute, false) == clock12, $"{clock24} is {clock12}");
    }
}
