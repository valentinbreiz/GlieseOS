namespace GlieseOS.Timekeeping;

/// <summary>What a timer does.</summary>
internal enum TimerState
{
    /// <summary>It was given no length.</summary>
    Idle,

    Running,
    Paused
}
