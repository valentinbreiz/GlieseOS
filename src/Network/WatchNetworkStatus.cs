using GlieseOS.Settings;

namespace GlieseOS.Network;

/// <summary>
/// The watch's place on its network as it is at a moment: what a screen shows of it. One is
/// never changed: <see cref="WatchNetwork"/> makes another when something of it does. A text
/// is empty for what the watch does not have.
/// </summary>
internal sealed class WatchNetworkStatus
{
    /// <summary>How far the watch got.</summary>
    public WatchNetworkState State { get; init; }

    /// <summary>The name of the WiFi network the watch is on, or was told to join; a card that is no WiFi one has its own.</summary>
    public string Network { get; init; } = string.Empty;

    /// <summary>Why the watch is on no network, when it is known.</summary>
    public string Problem { get; init; } = string.Empty;

    /// <summary>The card's hardware address.</summary>
    public string MacAddress { get; init; } = string.Empty;

    /// <summary>The watch's address, the mask of its network, where it sends what is not for it, and the server it asks for the address of a name.</summary>
    public string Address { get; init; } = string.Empty;

    public string SubnetMask { get; init; } = string.Empty;

    public string Gateway { get; init; } = string.Empty;

    public string DnsServer { get; init; } = string.Empty;

    /// <summary>The setting that address was taken as: the one the user set last, once the watch has done as it says.</summary>
    public AddressSettings Setting { get; init; } = AddressSettings.Default;
}
