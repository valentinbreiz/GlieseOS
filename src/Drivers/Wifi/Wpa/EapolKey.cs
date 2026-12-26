using System;

namespace GlieseOS.Drivers.Wifi.Wpa;

/// <summary>
/// One message of a join's exchange of keys (an EAPOL-Key message, IEEE 802.1X and 802.11):
/// four bytes that say what it is and how long, then 95 bytes of fields, the high byte
/// first, and what it carries. Four of them make a join with a passphrase: the access
/// point's number, the station's with a check, the access point's keys, and a last check.
/// </summary>
internal sealed class EapolKey
{
    /// <summary>The type of the network packet these messages travel in.</summary>
    public const ushort PacketType = 0x888E;

    /// <summary>What a message's information word says.</summary>
    public const ushort VersionBits = 0x0003;
    public const ushort Pairwise = 0x0008;
    public const ushort Install = 0x0040;
    public const ushort Acknowledge = 0x0080;
    public const ushort Checked = 0x0100;
    public const ushort Secure = 0x0200;
    public const ushort Error = 0x0400;
    public const ushort Request = 0x0800;
    public const ushort Encrypted = 0x1000;

    /// <summary>The version of the arithmetic this driver does: SHA-1 for the check, AES for what is wrapped.</summary>
    public const int Sha1AndAes = 2;

    /// <summary>The four bytes before the fields: a version, what the message is, and the length of what follows.</summary>
    private const int HeaderLength = 4;
    private const byte OurVersion = 1;
    private const byte KeyMessage = 3;
    private const int KindAt = 1;
    private const int LengthAt = 2;

    /// <summary>The fields, from the message's start: 95 bytes, the first of which says which kind of network they are for.</summary>
    private const int FieldsLength = 95;
    private const byte ForWpa2 = 2;
    private const int DescriptorAt = 4;
    private const int InformationAt = 5;
    private const int KeyLengthAt = 7;
    private const int ReplayAt = 9;
    private const int ReplayLength = 8;
    private const int NonceAt = 17;
    private const int SequenceAt = 65;
    private const int SequenceLength = 8;
    private const int CheckAt = 81;
    private const int DataLengthAt = 97;
    private const int DataAt = 99;

    private EapolKey(byte[] whole)
    {
        Whole = whole;
        Information = High16(whole, InformationAt);
        KeyLength = High16(whole, KeyLengthAt);
        ulong replay = 0;
        for (int i = 0; i < ReplayLength; i++)
        {
            replay = (replay << 8) | whole[ReplayAt + i];
        }

        Replay = replay;
        Nonce = whole.AsSpan(NonceAt, WpaKeys.NonceLength).ToArray();
        Sequence = whole.AsSpan(SequenceAt, SequenceLength).ToArray();
        Data = whole.AsSpan(DataAt, High16(whole, DataLengthAt)).ToArray();
    }

    /// <summary>The message as it came, without anything that followed it in its packet.</summary>
    public byte[] Whole { get; }

    public ushort Information { get; }

    /// <summary>The length of the key the message is about.</summary>
    public ushort KeyLength { get; }

    /// <summary>The count its sender gives each message, so that an old one sent again is told.</summary>
    public ulong Replay { get; }

    public byte[] Nonce { get; }

    /// <summary>Where the access point is in the count of what it broadcasts, eight bytes, the low one first.</summary>
    public byte[] Sequence { get; }

    public byte[] Data { get; }

    /// <summary>The version of the arithmetic the message is made with.</summary>
    public int Version => Information & VersionBits;

    public bool Has(ushort bits)
    {
        return (Information & bits) == bits;
    }

    /// <summary>Reads a message out of what a packet of the type carries.</summary>
    /// <param name="why">What it is, when it is no message of a WPA2 join.</param>
    public static EapolKey? Read(ReadOnlySpan<byte> carried, out string why)
    {
        why = string.Empty;
        if (carried.Length < HeaderLength)
        {
            why = $"{carried.Length} bytes";
            return null;
        }

        if (carried[KindAt] != KeyMessage)
        {
            why = $"kind {carried[KindAt]}";
            return null;
        }

        // A packet may be filled up past its message: the message's own length says where it ends.
        int length = HeaderLength + High16(carried, LengthAt);
        if (length < HeaderLength + FieldsLength || length > carried.Length)
        {
            why = $"length {length} in {carried.Length}";
            return null;
        }

        if (carried[DescriptorAt] != ForWpa2)
        {
            why = $"descriptor {carried[DescriptorAt]}";
            return null;
        }

        int data = High16(carried, DataLengthAt);
        if (DataAt + data > length)
        {
            why = $"carries {data} in {length}";
            return null;
        }

        return new EapolKey(carried.Slice(0, length).ToArray());
    }

    /// <summary>Writes a station's message, with no check yet.</summary>
    /// <param name="replay">The count of the access point's message this one answers.</param>
    /// <param name="nonce">The station's nonce, or nothing for a message that has none.</param>
    public static byte[] Write(ushort information, ulong replay, ReadOnlySpan<byte> nonce, ReadOnlySpan<byte> data)
    {
        byte[] message = new byte[DataAt + data.Length];
        message[0] = OurVersion;
        message[KindAt] = KeyMessage;
        StoreHigh16(message, LengthAt, (ushort)(message.Length - HeaderLength));
        message[DescriptorAt] = ForWpa2;
        StoreHigh16(message, InformationAt, information);
        for (int i = 0; i < ReplayLength; i++)
        {
            message[ReplayAt + i] = (byte)(replay >> (8 * (ReplayLength - 1 - i)));
        }

        nonce.CopyTo(message.AsSpan(NonceAt));
        StoreHigh16(message, DataLengthAt, (ushort)data.Length);
        data.CopyTo(message.AsSpan(DataAt));
        return message;
    }

    /// <summary>Puts a message's check in it, under the key that checks them.</summary>
    public static void Sign(ReadOnlySpan<byte> checkKey, byte[] message)
    {
        Array.Clear(message, CheckAt, WpaKeys.CheckLength);
        byte[] check = new byte[WpaKeys.CheckLength];
        WpaKeys.Check(checkKey, message, check);
        check.CopyTo(message, CheckAt);
    }

    /// <summary>Whether the message's check is the one the key gives.</summary>
    public bool IsSignedWith(ReadOnlySpan<byte> checkKey)
    {
        byte[] message = (byte[])Whole.Clone();
        Array.Clear(message, CheckAt, WpaKeys.CheckLength);
        byte[] check = new byte[WpaKeys.CheckLength];
        WpaKeys.Check(checkKey, message, check);

        // Every byte is looked at whether or not an earlier one differed.
        int differs = 0;
        for (int i = 0; i < check.Length; i++)
        {
            differs |= check[i] ^ Whole[CheckAt + i];
        }

        return differs == 0;
    }

    private static ushort High16(ReadOnlySpan<byte> bytes, int at)
    {
        return (ushort)((bytes[at] << 8) | bytes[at + 1]);
    }

    private static void StoreHigh16(byte[] bytes, int at, ushort value)
    {
        bytes[at] = (byte)(value >> 8);
        bytes[at + 1] = (byte)value;
    }
}
