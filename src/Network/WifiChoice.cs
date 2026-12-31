namespace GlieseOS.Network;

/// <summary>
/// A WiFi network the user can choose: a name, whatever the number of access points that say
/// it. An access point is a <see cref="Drivers.Wifi.WifiNetwork"/>.
/// </summary>
internal sealed class WifiChoice
{
    /// <summary>The number of that name since the device started: another look at the networks around does not change it.</summary>
    public int Id { get; init; }

    /// <summary>The name, as its beacon has it.</summary>
    public byte[] NameBytes { get; init; } = [];

    /// <summary>How strong its nearest access point is heard, in dBm.</summary>
    public int Signal { get; init; }

    public WifiAccess Access { get; init; }

    /// <summary>Whether the device knows it: it needs no password to join it again.</summary>
    public bool IsKnown { get; init; }
}
