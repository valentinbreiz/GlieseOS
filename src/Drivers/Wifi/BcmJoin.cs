using System;

namespace GlieseOS.Drivers.Wifi;

/// <summary>
/// What a join is to the chip's firmware: its security set in a few variables, then one
/// order that names the network, the access point and its channel, and events that say how
/// it went. The keys the join's exchange gives are handed to the firmware, which encrypts
/// with them. This writes the order and a key, and reads what the firmware says it asked
/// the access point with.
/// <para>
/// The order has two layouts: the newer starts with a version. Which one a firmware takes
/// follows from the version of its own it gives when asked.
/// </para>
/// </summary>
internal static class BcmJoin
{
    /// <summary>The variables of the firmware a join goes through.</summary>
    public const string Variable = "join";
    public const string VersionVariable = "wlc_ver";
    public const string AuthenticationVariable = "auth";
    public const string KeyManagementVariable = "wpa_auth";
    public const string CiphersVariable = "wsec";
    public const string ProtectionVariable = "mfp";
    public const string ElementVariable = "wpaie";
    public const string KeyVariable = "wsec_key";
    public const string KeyAfterLastMessageVariable = "buf_key_b4_m4";
    public const string RoamingOffVariable = "roam_off";
    public const string AssociationVariable = "assoc_info";
    public const string RequestVariable = "assoc_req_ies";

    /// <summary>The commands a join uses that are about no variable.</summary>
    public const uint SetInfrastructure = 20;
    public const uint GetAccessPoint = 23;
    public const uint Leave = 52;
    public const uint SetPowerSave = 86;
    public const uint OpenPort = 121;
    public const uint GetSignal = 127;

    /// <summary>What the security variables take for WPA2 with a passphrase: its first writing, as the watch's own kernel writes it, and the one that stays.</summary>
    public const uint Wpa2Either = 0x80 | 0x40;
    public const uint Wpa2Passphrase = 0x80;
    public const uint OpenAuthentication = 0;
    public const uint AesCipher = 4;

    /// <summary>What they take for an open network: no management of keys, and no cipher.</summary>
    public const uint NoKeyManagement = 0;
    public const uint NoCipher = 0;

    /// <summary>The key of AES in the mode WPA2 uses it, as a key's algorithm.</summary>
    public const uint AesAlgorithm = 4;

    /// <summary>The two layouts of the order: the first has no version, the newer says 1 where a firmware reads it.</summary>
    public const int FirstLayout = 0;
    public const int NewerLayout = 1;

    /// <summary>The firmware's own version, eight words of two bytes: where its two numbers are.</summary>
    public const int VersionLength = 16;
    private const int MajorAt = 12;
    private const int MinorAt = 14;

    /// <summary>The order: a name of up to 32 bytes after its length, how to look for the access point, then the access point and its channels.</summary>
    private const int NameLength = 36;
    private const int LongestName = 32;
    private const int LookLength = 20;
    private const int KindOfLookAt = 0;
    private const int ProbesAt = 4;
    private const int ActiveTimeAt = 8;
    private const int PassiveTimeAt = 12;
    private const int HomeTimeAt = 16;
    private const int NewerStart = 4;
    private const int NewerAssociationStart = 4;
    private const int AddressLength = 6;
    private const int ChannelCountAt = 8;
    private const int ChannelsAt = 12;

    /// <summary>How the watch's own kernel has the firmware look for an access point it names with its channel: milliseconds on the channel, sending and listening, and a probe every twenty.</summary>
    private const int ActiveMilliseconds = 320;
    private const int PassiveMilliseconds = 400;
    private const int ProbeEveryMilliseconds = 20;

    /// <summary>A channel's word: its band in 15:14, twenty megahertz wide, its number in 7:0.</summary>
    private const ushort BandBits = 0xC000;
    private const ushort TwentyMegahertz = 0x1000;

    /// <summary>A key as the firmware takes one, 164 bytes: where the fields used are.</summary>
    public const int KeyLength = 164;
    private const int KeyLengthAt = 4;
    private const int KeyDataAt = 8;
    private const int LongestKey = 32;
    private const int AlgorithmAt = 112;
    private const int HasSequenceAt = 132;
    private const int SequenceHighAt = 140;
    private const int SequenceLowAt = 144;
    private const int KeyAddressAt = 156;
    private const int SequenceLength = 6;

    /// <summary>What the firmware says of the association: the lengths of what it asked with and of the answer, and flags.</summary>
    public const int AssociationLength = 1024;
    private const int RequestLengthAt = 0;
    private const int AssociationFlagsAt = 8;
    private const uint WasAgain = 0x01;
    private const int RequestFixedLength = 4;

    /// <summary>A value with an address the firmware takes or gives: the value, then the address, twelve bytes.</summary>
    public const int ValueWithAddressLength = 12;
    private const int ValueAddressAt = 4;

    /// <summary>The layout of the order a firmware takes, from what it says its version is.</summary>
    public static int LayoutFor(ReadOnlySpan<byte> version)
    {
        int major = version[MajorAt] | (version[MajorAt + 1] << 8);
        int minor = version[MinorAt] | (version[MinorAt + 1] << 8);
        return major >= 17 || (major == 16 && minor >= 1) || (major == 14 && (minor == 2 || minor == 4)) ? NewerLayout : FirstLayout;
    }

    /// <summary>The two numbers of a firmware's version, as they are written.</summary>
    public static string VersionText(ReadOnlySpan<byte> version)
    {
        return $"{version[MajorAt] | (version[MajorAt + 1] << 8)}.{version[MinorAt] | (version[MinorAt + 1] << 8)}";
    }

    /// <summary>The order to join one access point on its channel, in the layout the firmware takes.</summary>
    public static byte[] Order(int layout, WifiNetwork network)
    {
        bool newer = layout != FirstLayout;
        int start = newer ? NewerStart : 0;
        int associationAt = start + NameLength + LookLength + (newer ? NewerAssociationStart : 0);
        byte[] order = new byte[associationAt + ChannelsAt + 2];

        // Neither layout's version is written by the watch's own kernel: both stay 0.
        Store32(order, start, (uint)network.NameBytes.Length);
        network.NameBytes.AsSpan(0, Math.Min(network.NameBytes.Length, LongestName)).CopyTo(order.AsSpan(start + 4));

        // The kind of look and the time away are left to the firmware.
        int lookAt = start + NameLength;
        order[lookAt + KindOfLookAt] = 0xFF;
        Store32(order, lookAt + ProbesAt, ActiveMilliseconds / ProbeEveryMilliseconds);
        Store32(order, lookAt + ActiveTimeAt, ActiveMilliseconds);
        Store32(order, lookAt + PassiveTimeAt, PassiveMilliseconds);
        Store32(order, lookAt + HomeTimeAt, 0xFFFFFFFF);

        network.Address.CopyTo(order, associationAt);
        Store32(order, associationAt + ChannelCountAt, 1);
        ushort channel = ChannelWordOf(network);
        order[associationAt + ChannelsAt] = (byte)channel;
        order[associationAt + ChannelsAt + 1] = (byte)(channel >> 8);
        return order;
    }

    /// <summary>The word for the channel an access point's beacon is on, twenty megahertz wide: what a join names, whatever width the access point uses.</summary>
    public static ushort ChannelWordOf(WifiNetwork network)
    {
        return (ushort)((network.ChannelWord & BandBits) | TwentyMegahertz | (network.Channel & 0xFF));
    }

    /// <summary>A key for the firmware.</summary>
    /// <param name="index">Which key it is: 0 for the key of what is sent to one station, the access point's own number for the key of what it broadcasts.</param>
    /// <param name="address">The station the key is shared with; empty for the key of what is broadcast.</param>
    /// <param name="sequence">Where the sender is in its count of what it sent with the key, six bytes, the low one first.</param>
    public static byte[] Key(int index, ReadOnlySpan<byte> key, ReadOnlySpan<byte> address, ReadOnlySpan<byte> sequence)
    {
        if (key.Length > LongestKey || sequence.Length != SequenceLength)
        {
            throw new ArgumentException("A key is up to 32 bytes and its count six.", nameof(key));
        }

        byte[] bytes = new byte[KeyLength];
        Store32(bytes, 0, (uint)index);
        Store32(bytes, KeyLengthAt, (uint)key.Length);
        key.CopyTo(bytes.AsSpan(KeyDataAt));
        Store32(bytes, AlgorithmAt, AesAlgorithm);
        Store32(bytes, HasSequenceAt, 1);
        Store32(bytes, SequenceHighAt, ((uint)sequence[5] << 24) | ((uint)sequence[4] << 16) | ((uint)sequence[3] << 8) | sequence[2]);
        bytes[SequenceLowAt] = sequence[0];
        bytes[SequenceLowAt + 1] = sequence[1];
        address.CopyTo(bytes.AsSpan(KeyAddressAt));
        return bytes;
    }

    /// <summary>How many bytes of elements the firmware asked the access point with, from what it says of the association; 0 when it kept none.</summary>
    public static int RequestElementsLength(ReadOnlySpan<byte> association)
    {
        long length = Load32(association, RequestLengthAt);
        if (length == 0)
        {
            return 0;
        }

        // Its count holds what comes before the elements in a request, and an address more when the request was one to come back.
        length -= RequestFixedLength;
        if ((Load32(association, AssociationFlagsAt) & WasAgain) != 0)
        {
            length -= AddressLength;
        }

        return length < 0 || length > AssociationLength ? 0 : (int)length;
    }

    /// <summary>A value with the address it is about, as the firmware takes the two.</summary>
    public static byte[] ValueWithAddress(uint value, ReadOnlySpan<byte> address)
    {
        byte[] bytes = new byte[ValueWithAddressLength];
        Store32(bytes, 0, value);
        address.CopyTo(bytes.AsSpan(ValueAddressAt));
        return bytes;
    }

    /// <summary>A number as the firmware takes one: four bytes, the low one first.</summary>
    public static byte[] Number(uint value)
    {
        byte[] bytes = new byte[4];
        Store32(bytes, 0, value);
        return bytes;
    }

    public static uint Load32(ReadOnlySpan<byte> bytes, int at)
    {
        return bytes[at] | ((uint)bytes[at + 1] << 8) | ((uint)bytes[at + 2] << 16) | ((uint)bytes[at + 3] << 24);
    }

    private static void Store32(byte[] bytes, int at, uint value)
    {
        bytes[at] = (byte)value;
        bytes[at + 1] = (byte)(value >> 8);
        bytes[at + 2] = (byte)(value >> 16);
        bytes[at + 3] = (byte)(value >> 24);
    }
}
