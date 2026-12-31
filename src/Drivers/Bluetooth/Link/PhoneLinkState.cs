namespace GlieseOS.Drivers.Bluetooth.Link;

/// <summary>How far the watch is with its phone, in the order of the world's "bluetooth-state".</summary>
internal enum PhoneLinkState : byte
{
    /// <summary>The machine has no Bluetooth.</summary>
    Absent,

    /// <summary>It has one that does not work, or that stopped.</summary>
    Failed,

    /// <summary>It is turned off: no phone sees the watch.</summary>
    Off,

    /// <summary>The watch can be found, and no phone is on it.</summary>
    Waiting,

    /// <summary>A phone is on it, and has not shown yet that it is the one that was paired.</summary>
    Joining,

    /// <summary>The phone that was paired is on it.</summary>
    Connected,
}
