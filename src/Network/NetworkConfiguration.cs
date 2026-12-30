// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

namespace GlieseOS.Network;

/// <summary>
/// How the device's network is set, as the "system" interface gives it to an app: its device
/// and the addresses it has. A text is empty for what the device does not have.
/// </summary>
internal sealed class NetworkConfiguration
{
    /// <summary>The network device, as its driver names it.</summary>
    public string Device { get; init; } = string.Empty;

    /// <summary>The device's hardware address: six bytes in hexadecimal, a colon between them.</summary>
    public string MacAddress { get; init; } = string.Empty;

    /// <summary>The device's IPv4 address.</summary>
    public string Address { get; init; } = string.Empty;

    /// <summary>The mask of the network that address is in.</summary>
    public string SubnetMask { get; init; } = string.Empty;

    /// <summary>Where the device sends what is not for its own network.</summary>
    public string Gateway { get; init; } = string.Empty;

    /// <summary>The server the device asks for the address of a name.</summary>
    public string DnsServer { get; init; } = string.Empty;
}
