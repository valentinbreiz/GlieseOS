namespace GlieseOS.Drivers.Wifi;

/// <summary>How the WiFi chip stands with a network.</summary>
internal enum WifiRadioState
{
    /// <summary>There is no chip, or its firmware or its radio did not start.</summary>
    Absent,

    /// <summary>Its radio is up, and it is on no network.</summary>
    Off,

    /// <summary>It is joining one.</summary>
    Joining,

    /// <summary>It is on one.</summary>
    On,
}
