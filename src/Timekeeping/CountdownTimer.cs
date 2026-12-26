using System;

namespace GlieseOS.Timekeeping;

/// <summary>
/// A timer: a length of time that runs out. It counts on the processor's counter, so that a
/// clock that is set does not change it. Each time here is in milliseconds.
/// </summary>
internal sealed class CountdownTimer
{
    /// <summary>The longest a timer can be: a day.</summary>
    public const long MaxLength = 24 * 60 * 60 * 1000;

    /// <summary>When it ends while it runs, and what is left of it while it is paused.</summary>
    private long _end;
    private long _left;

    public TimerState State { get; private set; } = TimerState.Idle;

    /// <summary>The length it was given, with what was added to it.</summary>
    public long Length { get; private set; }

    public void Start(long length, long now)
    {
        Length = Math.Min(length, MaxLength);
        _end = now + Length;
        State = TimerState.Running;
    }

    public void Pause(long now)
    {
        if (State == TimerState.Running)
        {
            _left = Left(now);
            State = TimerState.Paused;
        }
    }

    public void Resume(long now)
    {
        if (State == TimerState.Paused)
        {
            _end = now + _left;
            State = TimerState.Running;
        }
    }

    /// <summary>Makes it longer, no further than the longest it can be.</summary>
    public void Add(long length, long now)
    {
        if (State == TimerState.Idle)
        {
            return;
        }

        long added = Math.Min(length, MaxLength - Left(now));
        Length += added;
        _end += added;
        _left += added;
    }

    public void Cancel()
    {
        State = TimerState.Idle;
    }

    /// <summary>What is left of it, 0 when it is idle.</summary>
    public long Left(long now)
    {
        return State switch
        {
            TimerState.Running => Math.Max(0, _end - now),
            TimerState.Paused => _left,
            _ => 0
        };
    }

    /// <summary>Whether it has just run out: it is idle again then, and says so once.</summary>
    public bool TakeEnd(long now)
    {
        if (State != TimerState.Running || now < _end)
        {
            return false;
        }

        State = TimerState.Idle;
        return true;
    }
}
