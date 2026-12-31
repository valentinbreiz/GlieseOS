using System;
using System.Text;
using GlieseOS.Drivers.Wifi.Wpa;

namespace GlieseOS.Drivers.Wifi;

/// <summary>What a network asks of who joins it, as its beacon says.</summary>
internal enum WifiSecurity
{
    /// <summary>Nothing: anyone joins.</summary>
    Open,

    /// <summary>The first encryption WiFi had, with a key every station shares.</summary>
    Wep,

    /// <summary>The first WPA, with a passphrase.</summary>
    Wpa,

    /// <summary>WPA2 with a passphrase.</summary>
    Wpa2,

    /// <summary>WPA2 or WPA3 with a passphrase, whichever the station knows.</summary>
    Wpa2OrWpa3,

    /// <summary>WPA3 with a passphrase.</summary>
    Wpa3,

    /// <summary>An account per user, checked by a server.</summary>
    Enterprise,

    /// <summary>Encrypted with no passphrase.</summary>
    EncryptedOpen,

    /// <summary>Something this driver does not know.</summary>
    Unknown,
}

/// <summary>
/// A network a scan found: one access point's beacon, as the chip's firmware reports it.
/// The same name on two bands is two of these.
/// </summary>
internal sealed class WifiNetwork
{
    /// <summary>The bands a channel's word names in 15:14.</summary>
    private const ushort BandBits = 0xC000;
    private const ushort Band5 = 0xC000;
    private const ushort Band6 = 0x4000;

    /// <summary>The beacon's capability bits: an ad-hoc network, and one that encrypts.</summary>
    public const ushort AdHoc = 0x0002;
    private const ushort Private = 0x0010;

    /// <summary>The elements of a beacon that say how a network is secured, and what starts each list of four bytes in them.</summary>
    private const byte RsnElement = 48;
    private const byte VendorElement = 221;
    private const int SuiteLength = 4;

    /// <summary>What stands in a text for bytes that are no UTF-8.</summary>
    private const char NotRead = '\uFFFD';

    /// <summary>The ways of proving who one is that the newer element names, by the last of their four bytes.</summary>
    private const byte AccountSuite = 1;
    private const byte PassphraseSuite = 2;
    private const byte FastAccountSuite = 3;
    private const byte FastPassphraseSuite = 4;
    private const byte AccountSha256Suite = 5;
    private const byte PassphraseSha256Suite = 6;
    private const byte Wpa3Suite = 8;
    private const byte FastWpa3Suite = 9;
    private const byte EncryptedOpenSuite = 18;

    /// <param name="name">The network's name as its beacon has it, up to 32 bytes; empty for a network that hides it.</param>
    /// <param name="address">The access point's address, six bytes.</param>
    /// <param name="channelWord">The firmware's word for the channel: its number in 7:0, its band in 15:14, its width between.</param>
    /// <param name="primaryChannel">The channel the beacon is on, when the firmware says; 0 when it does not.</param>
    /// <param name="signal">How strong the beacon was heard, in dBm.</param>
    /// <param name="capability">The beacon's capability bits.</param>
    /// <param name="elements">The beacon's elements, each a number, a length and that many bytes.</param>
    public WifiNetwork(byte[] name, byte[] address, ushort channelWord, byte primaryChannel, int signal, ushort capability, byte[] elements)
    {
        NameBytes = name;
        Address = address;
        ChannelWord = channelWord;
        Channel = primaryChannel != 0 ? primaryChannel : channelWord & 0xFF;
        Signal = signal;
        Capability = capability;
        Elements = elements;
        Security = SecurityOf(capability, elements);
        Name = Printable(name);
    }

    public byte[] NameBytes { get; }

    /// <summary>The name as a panel can write it: a byte no panel shows is a "?", and a hidden name is empty.</summary>
    public string Name { get; }

    public byte[] Address { get; }

    public ushort ChannelWord { get; }

    /// <summary>The channel the access point's beacon is on.</summary>
    public int Channel { get; }

    /// <summary>The band, as its gigahertz: 2 for 2.4 GHz, 5 or 6.</summary>
    public int Band => (ChannelWord & BandBits) switch
    {
        Band5 => 5,
        Band6 => 6,
        _ => 2,
    };

    public int Signal { get; }

    public ushort Capability { get; }

    public byte[] Elements { get; }

    public WifiSecurity Security { get; }

    /// <summary>The security in a word, for a panel.</summary>
    public string SecurityText => Security switch
    {
        WifiSecurity.Open => "open",
        WifiSecurity.Wep => "wep",
        WifiSecurity.Wpa => "wpa",
        WifiSecurity.Wpa2 => "wpa2",
        WifiSecurity.Wpa2OrWpa3 => "wpa2/3",
        WifiSecurity.Wpa3 => "wpa3",
        WifiSecurity.Enterprise => "eap",
        WifiSecurity.EncryptedOpen => "owe",
        _ => "?",
    };

    /// <summary>The access point's address as it is written.</summary>
    public string AddressText => $"{Address[0]:X2}:{Address[1]:X2}:{Address[2]:X2}:{Address[3]:X2}:{Address[4]:X2}:{Address[5]:X2}";

    /// <summary>Whether this is the same access point on the same band as <paramref name="other"/>.</summary>
    public bool IsSameAs(WifiNetwork other)
    {
        return (ChannelWord & BandBits) == (other.ChannelWord & BandBits) && Address.AsSpan().SequenceEqual(other.Address) && NameBytes.AsSpan().SequenceEqual(other.NameBytes);
    }

    /// <summary>The first element of a kind among a beacon's; empty when there is none or the elements do not check.</summary>
    /// <param name="vendorType">For a vendor's element, the four bytes it starts with; null for any other kind.</param>
    public static ReadOnlySpan<byte> Element(ReadOnlySpan<byte> elements, byte number, ReadOnlySpan<byte> vendorType = default)
    {
        int at = 0;
        while (at + 2 <= elements.Length)
        {
            int length = elements[at + 1];
            if (at + 2 + length > elements.Length)
            {
                break;
            }

            ReadOnlySpan<byte> body = elements.Slice(at + 2, length);
            if (elements[at] == number && (vendorType.IsEmpty || body.StartsWith(vendorType)))
            {
                return body;
            }

            at += 2 + length;
        }

        return default;
    }

    private static WifiSecurity SecurityOf(ushort capability, ReadOnlySpan<byte> elements)
    {
        ReadOnlySpan<byte> newer = Element(elements, RsnElement);
        if (!newer.IsEmpty)
        {
            return SecurityOfNewer(newer);
        }

        // The first WPA says the same in an element of Microsoft's.
        if (!Element(elements, VendorElement, [0x00, 0x50, 0xF2, 0x01]).IsEmpty)
        {
            return WifiSecurity.Wpa;
        }

        return (capability & Private) != 0 ? WifiSecurity.Wep : WifiSecurity.Open;
    }

    /// <summary>
    /// The newer element: a version, the cipher of what is sent to all, a count and that
    /// many ciphers for what is sent to one, then a count and that many ways of proving who
    /// one is. An element that stops before those names none, and the standard then means
    /// an account checked by a server.
    /// </summary>
    private static WifiSecurity SecurityOfNewer(ReadOnlySpan<byte> element)
    {
        int at = 2 + SuiteLength;
        if (at + 2 > element.Length)
        {
            return WifiSecurity.Enterprise;
        }

        at += 2 + ((element[at] | (element[at + 1] << 8)) * SuiteLength);
        if (at + 2 > element.Length)
        {
            return WifiSecurity.Enterprise;
        }

        int count = element[at] | (element[at + 1] << 8);
        at += 2;
        bool passphrase = false;
        bool wpa3 = false;
        bool account = false;
        bool encryptedOpen = false;
        for (int i = 0; i < count && at + SuiteLength <= element.Length; i++, at += SuiteLength)
        {
            // The standard's own ways start with 00-0F-AC; any other maker's is not known here.
            if (element[at] != 0x00 || element[at + 1] != 0x0F || element[at + 2] != 0xAC)
            {
                continue;
            }

            switch (element[at + 3])
            {
                case PassphraseSuite:
                case FastPassphraseSuite:
                case PassphraseSha256Suite:
                    passphrase = true;
                    break;
                case Wpa3Suite:
                case FastWpa3Suite:
                    wpa3 = true;
                    break;
                case AccountSuite:
                case FastAccountSuite:
                case AccountSha256Suite:
                    account = true;
                    break;
                case EncryptedOpenSuite:
                    encryptedOpen = true;
                    break;
            }
        }

        if (passphrase)
        {
            return wpa3 ? WifiSecurity.Wpa2OrWpa3 : WifiSecurity.Wpa2;
        }

        if (wpa3)
        {
            return WifiSecurity.Wpa3;
        }

        if (account)
        {
            return WifiSecurity.Enterprise;
        }

        return encryptedOpen ? WifiSecurity.EncryptedOpen : WifiSecurity.Unknown;
    }

    /// <summary>
    /// A name as a screen writes it. The standard does not say what its bytes are, and most
    /// that are not plain letters are UTF-8: those that are not are written byte by byte
    /// (<see cref="Printable"/>).
    /// </summary>
    public static string Readable(byte[] name)
    {
        string plain = Printable(name);
        if (plain.Length == 0)
        {
            return plain;
        }

        string text = Encoding.UTF8.GetString(name);
        for (int i = 0; i < text.Length; i++)
        {
            if (char.IsControl(text[i]) || text[i] == NotRead)
            {
                return plain;
            }
        }

        return text;
    }

    /// <summary>A name's bytes as a panel can write them.</summary>
    public static string Printable(byte[] name)
    {
        // A name of zeros is a hidden one too: some access points send its length and no letter.
        bool hidden = true;
        for (int i = 0; i < name.Length; i++)
        {
            hidden &= name[i] == 0;
        }

        if (hidden)
        {
            return string.Empty;
        }

        StringBuilder text = new(name.Length);
        for (int i = 0; i < name.Length; i++)
        {
            char c = (char)name[i];
            text.Append(c >= ' ' && c < 0x7F ? c : '?');
        }

        return text.ToString();
    }
}
