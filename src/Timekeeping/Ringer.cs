using System.Collections.Generic;

namespace GlieseOS.Timekeeping;

/// <summary>
/// What rings now, one thing at a time, and the alarms that were put off for a while. An alarm
/// that rings once is on until it is stopped: put off, it is still to ring. The times are on the
/// processor's counter, in milliseconds.
/// </summary>
internal sealed class Ringer
{
    /// <summary>How long an alarm is put off for.</summary>
    public const int SnoozeMinutes = 10;

    private const long SnoozeMilliseconds = SnoozeMinutes * 60 * 1000;

    private readonly List<Ring> _rings = [];

    /// <summary>The alarms put off, and when each rings again.</summary>
    private readonly List<Alarm> _snoozed = [];
    private readonly List<long> _snoozedUntil = [];

    /// <summary>What rings, null for nothing.</summary>
    public Ring? Current => _rings.Count == 0 ? null : _rings[0];

    /// <summary>Has an alarm ring. One that rings already, for want of an answer, does not ring twice.</summary>
    public void Add(Alarm alarm)
    {
        ForgetSnooze(alarm);
        for (int i = 0; i < _rings.Count; i++)
        {
            if (ReferenceEquals(_rings[i].Alarm, alarm))
            {
                return;
            }
        }

        _rings.Add(new Ring(alarm));
    }

    /// <summary>Has the timer that ran out ring.</summary>
    public void Add(long timerLength)
    {
        _rings.Add(new Ring(timerLength));
    }

    /// <summary>Stops what rings. An alarm that rings once is off from then on.</summary>
    public void Stop()
    {
        if (Current is not Ring ring)
        {
            return;
        }

        _rings.RemoveAt(0);
        if (ring.Alarm is Alarm alarm && alarm.Days == AlarmDays.None)
        {
            alarm.On = false;
        }
    }

    /// <summary>Puts off the alarm that rings. The timer is stopped.</summary>
    public void Snooze(long now)
    {
        if (Current?.Alarm is not Alarm alarm)
        {
            Stop();
            return;
        }

        _rings.RemoveAt(0);
        _snoozed.Add(alarm);
        _snoozedUntil.Add(now + SnoozeMilliseconds);
    }

    /// <summary>Has the alarms ring that were put off until now.</summary>
    public void Check(long now)
    {
        for (int i = _snoozed.Count - 1; i >= 0; i--)
        {
            if (now >= _snoozedUntil[i])
            {
                Add(_snoozed[i]);
            }
        }
    }

    /// <summary>How long until an alarm that was put off rings again, null for one that was not.</summary>
    public long? SnoozeLeft(Alarm alarm, long now)
    {
        int index = _snoozed.IndexOf(alarm);
        return index < 0 ? null : _snoozedUntil[index] - now;
    }

    /// <summary>Nothing rings any more, nor will for having been put off.</summary>
    public void Clear()
    {
        _rings.Clear();
        _snoozed.Clear();
        _snoozedUntil.Clear();
    }

    /// <summary>An alarm that was put off does not ring again for that: it was turned off, changed or deleted.</summary>
    public void ForgetSnooze(Alarm alarm)
    {
        int index = _snoozed.IndexOf(alarm);
        if (index >= 0)
        {
            _snoozed.RemoveAt(index);
            _snoozedUntil.RemoveAt(index);
        }
    }
}
