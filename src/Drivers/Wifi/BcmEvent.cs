using System;

namespace GlieseOS.Drivers.Wifi;

/// <summary>
/// Something the chip's firmware tells its host without being asked: a network a scan found,
/// a scan that is over, a link that came up. It comes as a network packet from the firmware
/// to the host, of a type of Broadcom's: four bytes that say where the packet starts, the
/// packet's two addresses and its type, ten bytes that say it is Broadcom's event, then the
/// event (48 bytes, the high byte first) and what it carries. The watch's own kernel tells
/// an event from the network's packets by that type alone, whatever kind of frame brought it.
/// </summary>
internal sealed class BcmEvent
{
    /// <summary>The events this driver knows by their number.</summary>
    public const uint ScanResult = 69;

    /// <summary>How a scan's event says it went: over, stopped before its end, or one more network of a scan that goes on.</summary>
    public const uint Success = 0;
    public const uint Aborted = 4;
    public const uint Partial = 8;

    /// <summary>The highest event number there is, plus one: what the length of the firmware's mask of events comes from.</summary>
    public const int EventCount = 209;

    /// <summary>The four bytes before the packet: the version of that header in 7:4 of the first, and in the last how many words of four bytes come before the packet.</summary>
    private const int LinkHeaderLength = 4;
    private const int LinkVersionShift = 4;
    private const int LinkVersion = 2;
    private const int OldLinkVersion = 1;
    private const int WordsBeforeAt = 3;

    /// <summary>The packet's own start: two addresses, then its type.</summary>
    private const int TypeAt = 12;
    private const ushort BroadcomType = 0x886C;

    /// <summary>The ten bytes after the type: a kind, a length counted from the byte after it to the packet's end, a version, Broadcom's own three bytes, and what Broadcom's packet is.</summary>
    private const int KindAt = 14;
    private const int LengthAt = 16;
    private const int LengthCountsFrom = 18;
    private const int MakerAt = 19;
    private const int SubKindAt = 22;
    private const ushort LongKind = 0x8001;
    private const ushort EventSubKind = 1;

    /// <summary>The event itself, 48 bytes: where each of its fields is in the packet.</summary>
    private const int FlagsAt = 26;
    private const int NumberAt = 28;
    private const int StatusAt = 32;
    private const int ReasonAt = 36;
    private const int AuthenticationAt = 40;
    private const int DataLengthAt = 44;
    private const int AddressAt = 48;
    private const int InterfaceAt = 70;
    private const int DataAt = 72;
    private const int AddressLength = 6;

    /// <summary>The bytes that follow what an event carries.</summary>
    private const int Padding = 2;

    private BcmEvent(uint number, uint status, uint reason, uint authentication, ushort flags, byte @interface, byte[] address, byte[] data)
    {
        Number = number;
        Status = status;
        Reason = reason;
        Authentication = authentication;
        Flags = flags;
        Interface = @interface;
        Address = address;
        Data = data;
    }

    /// <summary>Which event it is, how it went, and why.</summary>
    public uint Number { get; }

    public uint Status { get; }

    public uint Reason { get; }

    /// <summary>The kind of authentication an event about one names.</summary>
    public uint Authentication { get; }

    public ushort Flags { get; }

    /// <summary>The firmware's interface the event is about.</summary>
    public byte Interface { get; }

    /// <summary>The address the event is about, six bytes: an access point's, most often.</summary>
    public byte[] Address { get; }

    /// <summary>What the event carries.</summary>
    public byte[] Data { get; }

    /// <summary>Reads an event out of a packet from the firmware.</summary>
    /// <param name="content">What the frame carried, from the end of its own header.</param>
    /// <param name="isEvent">Whether the packet is of the type events have. One that is not is the network's.</param>
    /// <param name="why">What did not check, when the packet has the type of an event and is none the watch's own kernel would take.</param>
    /// <returns>The event, or null.</returns>
    public static BcmEvent? Read(ReadOnlySpan<byte> content, out bool isEvent, out string why)
    {
        why = string.Empty;
        isEvent = false;
        if (content.Length < LinkHeaderLength)
        {
            why = $"{content.Length} bytes";
            return null;
        }

        // The older version of the four bytes has no words before the packet.
        int version = content[0] >> LinkVersionShift;
        if (version != LinkVersion && version != OldLinkVersion)
        {
            why = $"link version {version}";
            return null;
        }

        int start = LinkHeaderLength + (version == LinkVersion ? content[WordsBeforeAt] * 4 : 0);
        if (start + TypeAt + 2 > content.Length)
        {
            why = $"{content.Length} bytes, packet at {start}";
            return null;
        }

        ReadOnlySpan<byte> packet = content.Slice(start);
        if (High16(packet, TypeAt) != BroadcomType)
        {
            return null;
        }

        isEvent = true;
        if (packet.Length < DataAt)
        {
            why = $"{packet.Length} bytes";
            return null;
        }

        if (High16(packet, KindAt) != LongKind || packet[MakerAt] != 0x00 || packet[MakerAt + 1] != 0x10 || packet[MakerAt + 2] != 0x18 || High16(packet, SubKindAt) != EventSubKind)
        {
            why = $"kind {High16(packet, KindAt):X} {High16(packet, SubKindAt):X}";
            return null;
        }

        // The two lengths the watch's own kernel checks: the one the ten bytes name, and
        // the one of what the event carries. A packet neither fits is dropped there.
        int named = High16(packet, LengthAt);
        if (LengthCountsFrom + named != packet.Length)
        {
            why = $"length {named} in {packet.Length}";
            return null;
        }

        uint carried = High32(packet, DataLengthAt);
        if (DataAt + (long)carried + Padding != packet.Length)
        {
            why = $"carries {carried} in {packet.Length}";
            return null;
        }

        return new BcmEvent(
            High32(packet, NumberAt),
            High32(packet, StatusAt),
            High32(packet, ReasonAt),
            High32(packet, AuthenticationAt),
            High16(packet, FlagsAt),
            packet[InterfaceAt],
            packet.Slice(AddressAt, AddressLength).ToArray(),
            packet.Slice(DataAt, (int)carried).ToArray());
    }

    private static ushort High16(ReadOnlySpan<byte> bytes, int at)
    {
        return (ushort)((bytes[at] << 8) | bytes[at + 1]);
    }

    private static uint High32(ReadOnlySpan<byte> bytes, int at)
    {
        return ((uint)bytes[at] << 24) | ((uint)bytes[at + 1] << 16) | ((uint)bytes[at + 2] << 8) | bytes[at + 3];
    }
}
