// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

namespace PegasiOS.Settings;

/// <summary>
/// How the phone takes its network address: from a DHCP server, or the four addresses the
/// user set by hand. The four are kept while the phone asks a server, for the next time the
/// user sets them.
/// </summary>
internal sealed class AddressSettings
{
    /// <summary>The phone's own: a server gives the address, and nothing was set by hand.</summary>
    public static readonly AddressSettings Default = new(true, string.Empty, string.Empty, string.Empty, string.Empty);

    /// <summary>Whether a DHCP server gives the phone its address.</summary>
    public bool Automatic { get; }

    /// <summary>The phone's IPv4 address, set by hand. Empty when none was.</summary>
    public string Address { get; }

    /// <summary>The mask of the network that address is in.</summary>
    public string SubnetMask { get; }

    /// <summary>Where the phone sends what is not for its own network. Empty for none.</summary>
    public string Gateway { get; }

    /// <summary>The server the phone asks for the address of a name. Empty for none.</summary>
    public string DnsServer { get; }

    public AddressSettings(bool automatic, string address, string subnetMask, string gateway, string dnsServer)
    {
        Automatic = automatic;
        Address = address;
        SubnetMask = subnetMask;
        Gateway = gateway;
        DnsServer = dnsServer;
    }

    /// <summary>
    /// Whether the four texts are an address the phone can take by hand: an address and a
    /// mask, a gateway and a DNS server that are each an address or empty.
    /// </summary>
    public static bool IsValidManual(string address, string subnetMask, string gateway, string dnsServer)
    {
        return TryParse(address, out _)
            && TryParse(subnetMask, out uint mask) && IsMask(mask)
            && (gateway.Length == 0 || TryParse(gateway, out _))
            && (dnsServer.Length == 0 || TryParse(dnsServer, out _));
    }

    /// <summary>
    /// Reads an IPv4 address as people write it: four numbers from 0 to 255, a dot between two,
    /// nothing else. A rule of the phone's own: it does not take what a looser reading would
    /// ("1,0.0.0.1", spaces, a sign).
    /// </summary>
    /// <param name="text">The address as it is written.</param>
    /// <param name="value">The address, its first number in the highest byte.</param>
    public static bool TryParse(string text, out uint value)
    {
        value = 0;
        int part = 0;
        int number = 0;
        int digits = 0;
        for (int i = 0; i <= text.Length; i++)
        {
            if (i == text.Length || text[i] == '.')
            {
                if (digits == 0 || part > 3)
                {
                    return false;
                }

                value = (value << 8) | (uint)number;
                part++;
                number = 0;
                digits = 0;
                continue;
            }

            char c = text[i];
            if (c < '0' || c > '9' || digits == 3)
            {
                return false;
            }

            number = (number * 10) + (c - '0');
            digits++;
            if (number > 255)
            {
                return false;
            }
        }

        return part == 4;
    }

    /// <summary>A mask: ones from the highest bit, then zeros, and one bit set at least.</summary>
    private static bool IsMask(uint mask)
    {
        uint zeros = ~mask;
        return mask != 0 && (zeros & (zeros + 1)) == 0;
    }
}
