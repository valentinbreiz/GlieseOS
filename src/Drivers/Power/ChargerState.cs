namespace GlieseOS.Drivers.Power;

/// <summary>What the power chip's charger is doing, by the number its state register gives.</summary>
internal enum ChargerState
{
    /// <summary>The battery is full enough: no charge is started.</summary>
    Inhibited = 0,

    /// <summary>A very empty battery is brought up, first with next to no current, then with little.</summary>
    Trickle = 1,
    Precharge = 2,

    /// <summary>The battery takes the most it may, then less and less as it nears its full voltage.</summary>
    Full = 3,
    Taper = 4,

    /// <summary>The charge is over.</summary>
    Done = 5,

    Paused = 6,
    Off = 7,
}
