using System;
using System.Collections.Generic;

namespace GlieseOS.Timekeeping;

/// <summary>
/// The device's alarms, in the order of their times, and what says which ring as the clock goes
/// on. The clock is the device's own, in its time zone: an alarm at 7:00 rings when the device
/// shows 7:00.
/// </summary>
internal sealed class AlarmBook
{
    /// <summary>The most alarms there can be.</summary>
    public const int MaxAlarms = 20;

    /// <summary>
    /// The kernel waits for an app at times (an install, a server that is slow), and the minute
    /// of an alarm can pass meanwhile: the alarms of the last minutes ring then, as long as they
    /// are no more than that many. A clock that went further was set, and what it went over does
    /// not ring.
    /// </summary>
    private const int LateMinutes = 10;

    private readonly List<Alarm> _alarms = [];

    /// <summary>The id of the last alarm that was added.</summary>
    private int _lastId;

    /// <summary>The last minute the alarms were looked at for.</summary>
    private DateTime _seen;

    public IReadOnlyList<Alarm> Alarms => _alarms;

    /// <summary>Adds an alarm, on, that rings once.</summary>
    /// <returns>The alarm, null when there are as many as there can be.</returns>
    public Alarm? Add(int minutes)
    {
        if (_alarms.Count >= MaxAlarms)
        {
            return null;
        }

        Alarm alarm = new(minutes)
        {
            Id = ++_lastId
        };
        Insert(alarm);
        return alarm;
    }

    public void Remove(Alarm alarm)
    {
        _alarms.Remove(alarm);
    }

    public void Clear()
    {
        _alarms.Clear();
    }

    /// <summary>The alarm that has that id, null for none.</summary>
    public Alarm? Find(int id)
    {
        for (int i = 0; i < _alarms.Count; i++)
        {
            if (_alarms[i].Id == id)
            {
                return _alarms[i];
            }
        }

        return null;
    }

    /// <summary>Gives an alarm another time, and turns it on.</summary>
    public void SetTime(Alarm alarm, int minutes)
    {
        _alarms.Remove(alarm);
        alarm.Minutes = minutes;
        alarm.Rang = default;
        alarm.On = true;
        Insert(alarm);
    }

    /// <summary>The alarm that rings first after that time, null when none is on.</summary>
    /// <param name="at">When it rings.</param>
    public Alarm? Next(DateTime now, out DateTime at)
    {
        Alarm? first = null;
        at = default;
        for (int i = 0; i < _alarms.Count; i++)
        {
            if (_alarms[i].Next(now) is DateTime next && (first is null || next < at))
            {
                first = _alarms[i];
                at = next;
            }
        }

        return first;
    }

    /// <summary>Adds to a list the alarms that ring now. Call it as often as the clock is read.</summary>
    public void Check(DateTime now, List<Alarm> ringing)
    {
        DateTime minute = now.Date.AddMinutes((now.Hour * 60) + now.Minute);
        if (minute == _seen)
        {
            return;
        }

        bool wasSet = minute < _seen || minute - _seen > TimeSpan.FromMinutes(LateMinutes);
        DateTime at = wasSet ? minute : _seen.AddMinutes(1);
        _seen = minute;
        for (; at <= minute; at = at.AddMinutes(1))
        {
            for (int i = 0; i < _alarms.Count; i++)
            {
                if (_alarms[i].RingsAt(at))
                {
                    _alarms[i].Rang = at;
                    ringing.Add(_alarms[i]);
                }
            }
        }
    }

    /// <summary>Puts an alarm after those that are not later than it.</summary>
    private void Insert(Alarm alarm)
    {
        int index = 0;
        while (index < _alarms.Count && _alarms[index].Minutes <= alarm.Minutes)
        {
            index++;
        }

        _alarms.Insert(index, alarm);
    }
}
