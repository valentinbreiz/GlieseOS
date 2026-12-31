namespace GlieseOS.Drivers.Wifi;

/// <summary>Something the kernel asks of the WiFi chip, which its thread does once it is done with what it does (<see cref="WifiRadio"/>).</summary>
internal sealed class WifiRequest
{
    public WifiRequestKind Kind { get; }

    /// <summary>For a join, the networks that will do: the one of them heard best is joined, then the next when it does not take the station.</summary>
    public WifiKnownNetwork[] Networks { get; }

    public WifiRequest(WifiRequestKind kind, WifiKnownNetwork[]? networks = null)
    {
        Kind = kind;
        Networks = networks ?? [];
    }
}
