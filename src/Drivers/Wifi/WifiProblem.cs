namespace GlieseOS.Drivers.Wifi;

/// <summary>Why the chip is not on the network it was told to join, or is on it no more.</summary>
internal enum WifiProblem
{
    /// <summary>It is, or it was told to be on none.</summary>
    None,

    /// <summary>The network turned the passphrase down.</summary>
    Passphrase,

    /// <summary>The network was not heard.</summary>
    NotHeard,

    /// <summary>The network did not take the station, or let it go since.</summary>
    Refused,
}
