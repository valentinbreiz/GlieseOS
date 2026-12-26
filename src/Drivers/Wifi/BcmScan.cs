using System;

namespace GlieseOS.Drivers.Wifi;

/// <summary>
/// What a scan is to the chip's firmware: one order that says what to look for, then an
/// event for each network found, and a last one when the scan is over. This writes the
/// order and reads a network out of an event.
/// <para>
/// The order has two layouts. The firmware says which it takes when asked its version of
/// scans: 2 or 3 for the newer one, which starts with a version and a length, and no answer
/// for the first one.
/// </para>
/// </summary>
internal static class BcmScan
{
    /// <summary>The firmware's variable a scan is ordered through, and the one that says which layout it takes.</summary>
    public const string Variable = "escan";
    public const string VersionVariable = "scan_ver";

    /// <summary>The versions of the newer layout; 0 here stands for the first layout, which has none.</summary>
    public const int FirstLayout = 0;
    public const int SecondVersion = 2;
    public const int ThirdVersion = 3;

    /// <summary>The order's start: its version, what to do, and a number the firmware gives back in each result.</summary>
    private const int OrderHeaderLength = 8;
    private const int ActionAt = 4;
    private const int ScanNumberAt = 6;
    private const uint FirstLayoutVersion = 1;
    private const ushort Start = 1;

    /// <summary>The first layout of what to look for, 64 bytes: where its fields are from its start.</summary>
    private const int FirstLength = 64;
    private const int FirstAddressAt = 36;
    private const int FirstKindAt = 42;
    private const int FirstTimesAt = 44;

    /// <summary>The newer layout, 72 bytes: a version and a length first, and a byte of flags about names.</summary>
    private const int NewerLength = 72;
    private const int NewerLengthAt = 2;
    private const int NewerAddressAt = 40;
    private const int NewerKindAt = 46;
    private const int NewerNameFlagsAt = 47;
    private const int NewerTimesAt = 52;

    /// <summary>Any kind of network, and the networks that 2.4 and 5 GHz beacons say are on 6 GHz too.</summary>
    private const byte AnyKind = 2;
    private const byte WithNeighboursOn6 = 0x02;

    /// <summary>The four times of a scan (probes, on a channel, listening, away), each left to the firmware.</summary>
    private const int TimeCount = 4;
    private const int AddressLength = 6;

    /// <summary>A result: its length, a version, the scan's number and how many networks it holds, then the network.</summary>
    private const int ResultHeaderLength = 12;
    private const int ResultNumberAt = 8;
    private const int ResultCountAt = 10;
    private const int LongestResult = 64 * 1024;

    /// <summary>A network in a result, 132 bytes then its beacon's elements: where the fields used are.</summary>
    private const int NetworkLength = 132;
    private const int NetworkLengthAt = 4;
    private const int NetworkAddressAt = 8;
    private const int CapabilityAt = 16;
    private const int NameLengthAt = 18;
    private const int NameAt = 19;
    private const int LongestName = 32;
    private const int ChannelWordAt = 72;
    private const int SignalAt = 78;
    private const int PrimaryChannelAt = 88;
    private const int ElementsAt = 116;
    private const int ElementsLengthAt = 120;

    /// <summary>The order to look on every channel for every network, in the layout the firmware takes.</summary>
    /// <param name="version">What the firmware said its version of scans is: 2 or 3, or <see cref="FirstLayout"/>.</param>
    /// <param name="number">The scan's number, which each result gives back.</param>
    public static byte[] Order(int version, ushort number)
    {
        bool newer = version != FirstLayout;
        byte[] order = new byte[OrderHeaderLength + (newer ? NewerLength : FirstLength)];
        Store32(order, 0, newer ? (uint)version : FirstLayoutVersion);
        Store16(order, ActionAt, Start);
        Store16(order, ScanNumberAt, number);

        // No name and no channel: any network, on every channel. The address is everyone's.
        Span<byte> what = order.AsSpan(OrderHeaderLength);
        int addressAt = newer ? NewerAddressAt : FirstAddressAt;
        what.Slice(addressAt, AddressLength).Fill(0xFF);
        what[newer ? NewerKindAt : FirstKindAt] = AnyKind;
        what.Slice(newer ? NewerTimesAt : FirstTimesAt, TimeCount * 4).Fill(0xFF);
        if (newer)
        {
            Store16(what, 0, (ushort)version);
            Store16(what, NewerLengthAt, NewerLength);
            what[NewerNameFlagsAt] = WithNeighboursOn6;
        }

        return order;
    }

    /// <summary>Reads the network out of the event that reports one.</summary>
    /// <param name="data">What the event carries.</param>
    /// <param name="number">The number of the scan that is running.</param>
    /// <param name="why">What did not check, when the watch's own kernel would drop the result.</param>
    /// <returns>The network; null for a result that does not check, and for an ad-hoc network, which is no result to this driver (then <paramref name="why"/> is empty).</returns>
    public static WifiNetwork? Network(ReadOnlySpan<byte> data, ushort number, out string why)
    {
        why = string.Empty;
        if (data.Length < ResultHeaderLength + NetworkLength)
        {
            why = $"{data.Length} bytes";
            return null;
        }

        uint length = Load32(data, 0);
        if (length > LongestResult || length < ResultHeaderLength + NetworkLength || length > (uint)data.Length)
        {
            why = $"length {length} in {data.Length}";
            return null;
        }

        ushort from = Load16(data, ResultNumberAt);
        if (from != number)
        {
            why = $"scan {from}, not {number}";
            return null;
        }

        int count = Load16(data, ResultCountAt);
        if (count != 1)
        {
            why = $"{count} networks";
            return null;
        }

        ReadOnlySpan<byte> network = data.Slice(ResultHeaderLength, (int)length - ResultHeaderLength);
        if (Load32(network, NetworkLengthAt) != (uint)network.Length)
        {
            why = $"network of {Load32(network, NetworkLengthAt)} in {network.Length}";
            return null;
        }

        ushort capability = Load16(network, CapabilityAt);
        if ((capability & WifiNetwork.AdHoc) != 0)
        {
            return null;
        }

        int nameLength = network[NameLengthAt];
        int elementsAt = Load16(network, ElementsAt);
        uint elementsLength = Load32(network, ElementsLengthAt);
        if (nameLength > LongestName || elementsAt < NetworkLength || elementsLength > (uint)network.Length || elementsAt + (int)elementsLength > network.Length)
        {
            why = $"name {nameLength}, elements {elementsLength} at {elementsAt} in {network.Length}";
            return null;
        }

        return new WifiNetwork(
            network.Slice(NameAt, nameLength).ToArray(),
            network.Slice(NetworkAddressAt, AddressLength).ToArray(),
            Load16(network, ChannelWordAt),
            network[PrimaryChannelAt],
            (short)Load16(network, SignalAt),
            capability,
            network.Slice(elementsAt, (int)elementsLength).ToArray());
    }

    private static void Store16(Span<byte> bytes, int at, ushort value)
    {
        bytes[at] = (byte)value;
        bytes[at + 1] = (byte)(value >> 8);
    }

    private static void Store32(Span<byte> bytes, int at, uint value)
    {
        bytes[at] = (byte)value;
        bytes[at + 1] = (byte)(value >> 8);
        bytes[at + 2] = (byte)(value >> 16);
        bytes[at + 3] = (byte)(value >> 24);
    }

    private static ushort Load16(ReadOnlySpan<byte> bytes, int at)
    {
        return (ushort)(bytes[at] | (bytes[at + 1] << 8));
    }

    private static uint Load32(ReadOnlySpan<byte> bytes, int at)
    {
        return bytes[at] | ((uint)bytes[at + 1] << 8) | ((uint)bytes[at + 2] << 16) | ((uint)bytes[at + 3] << 24);
    }
}
