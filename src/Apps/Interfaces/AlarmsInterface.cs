// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;
using System.Collections.Generic;
using GlieseOS.Apps.Abi;
using GlieseOS.Timekeeping;
using GlieseOS.Wasm;

namespace GlieseOS.Apps.Interfaces;

/// <summary>
/// The "alarms" interface: what rings when its time comes, with the app closed. An app that is
/// left ends, so the alarms and the timer are the system's (<see cref="Timekeeper"/>), which
/// has them ring over whatever the device shows. An id no alarm has, or a time that is none,
/// is answered and stops nothing.
/// </summary>
internal static class AlarmsInterface
{
    public const string Name = "alarms";

    // An alarm as the world's record lays it in the app's memory: id, minutes, days, enabled,
    // rings-in, snoozed.
    private const int AlarmSize = 20;
    private const int AlarmAlignment = 4;
    private const int AlarmIdOffset = 0;
    private const int AlarmMinutesOffset = 4;
    private const int AlarmDaysOffset = 8;
    private const int AlarmEnabledOffset = 9;
    private const int AlarmRingsInOffset = 12;
    private const int AlarmSnoozedOffset = 16;

    // The timer: state, length, left.
    private const int TimerSize = 12;
    private const int TimerStateOffset = 0;
    private const int TimerLengthOffset = 4;
    private const int TimerLeftOffset = 8;

    /// <param name="writer">Writes what a function returns into the app's memory.</param>
    public static WasmImports Create(AppWriter writer)
    {
        WasmImports imports = new(AppAbi.Interface(Name));

        // all(result): the list's address and its count are written at "result".
        imports.AddAction("all", 1, (memory, arguments) => WriteAlarms(writer, arguments[0]));

        // add(minutes): the id of the new alarm, 0 for none. The others: 1 when it is done.
        imports.AddFunction("add", 1, (memory, arguments) => IsTime(arguments[0]) ? Timekeeper.Alarms.Add(arguments[0])?.Id ?? 0 : 0);
        imports.AddFunction("set-time", 2, (memory, arguments) => SetTime(arguments[0], arguments[1]));
        imports.AddFunction("set-days", 2, (memory, arguments) => SetDays(arguments[0], arguments[1]));
        imports.AddFunction("set-enabled", 2, (memory, arguments) => SetEnabled(arguments[0], arguments[1] != 0));
        imports.AddFunction("remove", 1, (memory, arguments) => Remove(arguments[0]));

        // timer(result): the record is written at "result".
        imports.AddAction("timer", 1, (memory, arguments) => WriteTimer(writer, arguments[0]));
        imports.AddFunction("start-timer", 1, (memory, arguments) => StartTimer(arguments[0]));
        imports.AddAction("pause-timer", 0, (memory, arguments) =>
        {
            Timekeeper.Timer.Pause(Timekeeper.Milliseconds);
            return 0;
        });
        imports.AddAction("resume-timer", 0, (memory, arguments) =>
        {
            Timekeeper.Timer.Resume(Timekeeper.Milliseconds);
            return 0;
        });
        imports.AddAction("extend-timer", 1, (memory, arguments) =>
        {
            Timekeeper.Timer.Add((uint)arguments[0], Timekeeper.Milliseconds);
            return 0;
        });
        imports.AddAction("cancel-timer", 0, (memory, arguments) =>
        {
            Timekeeper.Timer.Cancel();
            return 0;
        });
        return imports;
    }

    private static int WriteAlarms(AppWriter writer, int result)
    {
        const string Function = "alarms.all";

        writer.Require(result, 2 * sizeof(int), Function);

        // The alarms as they are now: the app's allocator is the app's code, and could change them.
        IReadOnlyList<Alarm> book = Timekeeper.Alarms.Alarms;
        Alarm[] alarms = new Alarm[book.Count];
        for (int i = 0; i < alarms.Length; i++)
        {
            alarms[i] = book[i];
        }

        DateTime now = SystemClock.Now;
        DateTime minute = now.Date.AddMinutes((now.Hour * 60) + now.Minute);
        long milliseconds = Timekeeper.Milliseconds;
        int list = writer.Allocate(AlarmAlignment, alarms.Length * AlarmSize, Function);
        for (int i = 0; i < alarms.Length; i++)
        {
            Alarm alarm = alarms[i];
            int record = list + (i * AlarmSize);
            int ringsIn = alarm.Next(now) is DateTime next ? (int)(next - minute).TotalMinutes : 0;
            writer.WriteInt32(record + AlarmIdOffset, alarm.Id, Function);
            writer.WriteInt32(record + AlarmMinutesOffset, alarm.Minutes, Function);
            writer.WriteByte(record + AlarmDaysOffset, (byte)alarm.Days, Function);
            writer.WriteBoolean(record + AlarmEnabledOffset, alarm.On, Function);
            writer.WriteInt32(record + AlarmRingsInOffset, ringsIn, Function);
            writer.WriteInt32(record + AlarmSnoozedOffset, (int)(Timekeeper.Ringer.SnoozeLeft(alarm, milliseconds) ?? 0), Function);
        }

        writer.WriteList(result, list, alarms.Length, Function);
        return 0;
    }

    private static int WriteTimer(AppWriter writer, int result)
    {
        const string Function = "alarms.timer";

        writer.Require(result, TimerSize, Function);
        CountdownTimer timer = Timekeeper.Timer;
        writer.WriteByte(result + TimerStateOffset, (byte)timer.State, Function);
        writer.WriteInt32(result + TimerLengthOffset, (int)timer.Length, Function);
        writer.WriteInt32(result + TimerLeftOffset, (int)timer.Left(Timekeeper.Milliseconds), Function);
        return 0;
    }

    private static int SetTime(int id, int minutes)
    {
        if (!IsTime(minutes) || Timekeeper.Alarms.Find(id) is not Alarm alarm)
        {
            return 0;
        }

        Timekeeper.Ringer.ForgetSnooze(alarm);
        Timekeeper.Alarms.SetTime(alarm, minutes);
        return 1;
    }

    private static int SetDays(int id, int days)
    {
        if (Timekeeper.Alarms.Find(id) is not Alarm alarm)
        {
            return 0;
        }

        alarm.Days = (AlarmDays)days & AlarmDays.EveryDay;
        return 1;
    }

    private static int SetEnabled(int id, bool enabled)
    {
        if (Timekeeper.Alarms.Find(id) is not Alarm alarm)
        {
            return 0;
        }

        Timekeeper.Ringer.ForgetSnooze(alarm);
        alarm.On = enabled;
        return 1;
    }

    private static int Remove(int id)
    {
        if (Timekeeper.Alarms.Find(id) is not Alarm alarm)
        {
            return 0;
        }

        Timekeeper.Ringer.ForgetSnooze(alarm);
        Timekeeper.Alarms.Remove(alarm);
        return 1;
    }

    private static int StartTimer(int milliseconds)
    {
        if (milliseconds is <= 0 or > (int)CountdownTimer.MaxLength)
        {
            return 0;
        }

        Timekeeper.Timer.Start(milliseconds, Timekeeper.Milliseconds);
        return 1;
    }

    private static bool IsTime(int minutes)
    {
        return minutes is >= 0 and < Alarm.MinutesInDay;
    }
}
