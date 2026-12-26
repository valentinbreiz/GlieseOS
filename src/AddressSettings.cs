namespace GlieseOS;

/// <summary>
/// How the watch takes its network address: from a DHCP server, or the four addresses its
/// user set by hand. The four are kept while the watch asks a server, for the next time they
/// are wanted. It is PegasiOS's own (src/PegasiOS/Settings/AddressSettings.cs), which is
/// stricter here about which machine's address one can be.
/// </summary>
internal sealed class AddressSettings
{
    /// <summary>The mask an address set by hand gets when the watch has none yet: a home network's.</summary>
    public const string UsualMask = "255.255.255.0";

    /// <summary>The first number of the addresses that name the machine itself, and the first of those that name no single one.</summary>
    private const uint Loopback = 127;
    private const uint FirstShared = 224;

    /// <summary>The watch's own: a server gives the address, and nothing was set by hand.</summary>
    public static readonly AddressSettings Default = new(true, string.Empty, string.Empty, string.Empty, string.Empty);

    /// <summary>Whether a DHCP server gives the watch its address.</summary>
    public bool Automatic { get; }

    /// <summary>The watch's address, set by hand. Empty when none was.</summary>
    public string Address { get; }

    /// <summary>The mask of the network that address is in.</summary>
    public string SubnetMask { get; }

    /// <summary>Where the watch sends what is not for its own network. Empty for none.</summary>
    public string Gateway { get; }

    /// <summary>The server the watch asks for the address of a name. Empty for none.</summary>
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
    /// Whether the four texts are an address the watch can take by hand: an address and a
    /// mask, a gateway and a DNS server that are each an address or empty.
    /// </summary>
    public static bool IsValidManual(string address, string subnetMask, string gateway, string dnsServer)
    {
        return IsMachine(address)
            && TryParse(subnetMask, out uint mask) && IsMask(mask)
            && (gateway.Length == 0 || IsMachine(gateway))
            && (dnsServer.Length == 0 || IsMachine(dnsServer));
    }

    /// <summary>
    /// Reads an address as people write it: four numbers from 0 to 255, a dot between two,
    /// nothing else.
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

    /// <summary>Whether a text is the address of one machine: not 0.0.0.0, nor one that names the machine itself or several.</summary>
    private static bool IsMachine(string text)
    {
        if (!TryParse(text, out uint value))
        {
            return false;
        }

        uint first = value >> 24;
        return first != 0 && first != Loopback && first < FirstShared;
    }

    /// <summary>A mask: ones from the highest bit, then zeros, and one bit set at least.</summary>
    private static bool IsMask(uint mask)
    {
        uint zeros = ~mask;
        return mask != 0 && (zeros & (zeros + 1)) == 0;
    }
}
