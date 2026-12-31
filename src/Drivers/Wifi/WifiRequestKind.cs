namespace GlieseOS.Drivers.Wifi;

/// <summary>What the kernel asks of the WiFi chip.</summary>
internal enum WifiRequestKind
{
    /// <summary>To look for the networks around.</summary>
    Look,

    /// <summary>To join a network, in the place of the one it is on.</summary>
    Join,

    /// <summary>To leave the network it is on.</summary>
    Leave,
}
