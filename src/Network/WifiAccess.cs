namespace GlieseOS.Network;

/// <summary>What a WiFi network asks of who joins it, as far as the device is concerned.</summary>
internal enum WifiAccess
{
    /// <summary>Nothing.</summary>
    Open,

    /// <summary>A password.</summary>
    Password,

    /// <summary>Something the device does not do yet: WPA3 alone, an account, or an encryption that is no longer one.</summary>
    Other,
}
