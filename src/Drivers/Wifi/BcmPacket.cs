using System;

namespace GlieseOS.Drivers.Wifi;

/// <summary>
/// A network packet as a frame carries it between the chip's firmware and the host: four
/// bytes first (a version in 7:4 of the first, a priority in the second, and in the last
/// how many words of four bytes the firmware put before the packet), then the packet: the
/// address it goes to, the one it comes from, its type, the high byte first, and the rest.
/// </summary>
internal static class BcmPacket
{
    /// <summary>The four bytes before a packet.</summary>
    public const int LinkHeaderLength = 4;
    private const int LinkVersionShift = 4;
    private const int LinkVersion = 2;
    private const int OldLinkVersion = 1;
    private const int PriorityAt = 1;
    private const int WordsBeforeAt = 3;

    /// <summary>A packet's own start: two addresses of six bytes, then its type.</summary>
    public const int AddressLength = 6;
    public const int SourceAt = 6;
    public const int TypeAt = 12;
    public const int HeaderLength = 14;

    /// <summary>The priority the watch's own kernel gives the messages of a join: the network's own traffic.</summary>
    public const byte ControlPriority = 7;

    /// <summary>Where the packet starts in what a frame carried.</summary>
    /// <param name="why">What did not check when it is not found: the watch's own kernel drops such a frame.</param>
    /// <returns>The packet's first byte; -1 when the frame holds none.</returns>
    public static int Start(ReadOnlySpan<byte> content, out string why)
    {
        why = string.Empty;
        if (content.Length < LinkHeaderLength)
        {
            why = $"{content.Length} bytes";
            return -1;
        }

        // The older version of the four bytes has no words before the packet.
        int version = content[0] >> LinkVersionShift;
        if (version != LinkVersion && version != OldLinkVersion)
        {
            why = $"link version {version}";
            return -1;
        }

        int start = LinkHeaderLength + (version == LinkVersion ? content[WordsBeforeAt] * 4 : 0);
        if (start + HeaderLength > content.Length)
        {
            why = $"{content.Length} bytes, packet at {start}";
            return -1;
        }

        return start;
    }

    /// <summary>A packet's type.</summary>
    public static ushort TypeOf(ReadOnlySpan<byte> packet)
    {
        return (ushort)((packet[TypeAt] << 8) | packet[TypeAt + 1]);
    }

    /// <summary>A whole packet of the network's for the firmware to send, the four bytes first: it goes with the priority of what asks for none.</summary>
    /// <param name="packet">The packet, from the address it goes to.</param>
    public static byte[] ToSend(ReadOnlySpan<byte> packet)
    {
        byte[] content = new byte[LinkHeaderLength + packet.Length];
        content[0] = LinkVersion << LinkVersionShift;
        packet.CopyTo(content.AsSpan(LinkHeaderLength));
        return content;
    }

    /// <summary>A packet for the firmware to send, the four bytes first.</summary>
    /// <param name="carried">What the packet carries after its type.</param>
    public static byte[] ToSend(ReadOnlySpan<byte> destination, ReadOnlySpan<byte> source, ushort type, byte priority, ReadOnlySpan<byte> carried)
    {
        byte[] content = new byte[LinkHeaderLength + HeaderLength + carried.Length];
        content[0] = LinkVersion << LinkVersionShift;
        content[PriorityAt] = priority;
        Span<byte> packet = content.AsSpan(LinkHeaderLength);
        destination.CopyTo(packet);
        source.CopyTo(packet.Slice(SourceAt));
        packet[TypeAt] = (byte)(type >> 8);
        packet[TypeAt + 1] = (byte)type;
        carried.CopyTo(packet.Slice(HeaderLength));
        return content;
    }
}
