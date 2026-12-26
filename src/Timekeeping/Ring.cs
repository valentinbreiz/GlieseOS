namespace GlieseOS.Timekeeping;

/// <summary>Something that rings: an alarm, or the timer that ran out.</summary>
internal sealed class Ring
{
    /// <summary>The alarm that rings, null for the timer.</summary>
    public Alarm? Alarm { get; }

    /// <summary>The length of the timer, in milliseconds, 0 for an alarm.</summary>
    public long TimerLength { get; }

    public Ring(Alarm alarm)
    {
        Alarm = alarm;
    }

    public Ring(long timerLength)
    {
        TimerLength = timerLength;
    }
}
