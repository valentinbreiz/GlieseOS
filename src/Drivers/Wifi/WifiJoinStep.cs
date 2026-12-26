namespace GlieseOS.Drivers.Wifi;

/// <summary>How far a join got.</summary>
internal enum WifiJoinStep
{
    /// <summary>None was tried: the build names no network, or the scan did not end.</summary>
    NotTried,

    /// <summary>The scan heard no network of that name that this driver joins.</summary>
    NotHeard,

    /// <summary>The firmware refused a setting or the order itself.</summary>
    Refused,

    /// <summary>The firmware was asked and no link came.</summary>
    Asked,

    /// <summary>The access point took the station, and the keys did not come.</summary>
    Linked,

    /// <summary>The keys are in the chip: the station is on the network.</summary>
    Joined,

    /// <summary>The access point let the station go after the keys.</summary>
    Left,
}
