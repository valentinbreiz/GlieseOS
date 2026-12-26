using System;

namespace GlieseOS.Drivers.Wifi;

/// <summary>
/// The packets the kernel gave to be sent and the chip did not take yet, the oldest first,
/// each copied into room set aside at the start: adding one asks for no memory, so that it
/// can be done under a lock with interrupts off. Nothing here takes that lock.
/// </summary>
internal sealed class WifiOutgoing
{
    /// <summary>The longest packet a network of this kind carries, with its two addresses and its type.</summary>
    public const int LongestPacket = 1514;

    /// <summary>How many packets wait at most; past it the kernel is told the next was not taken.</summary>
    public const int MostWaiting = 32;

    private readonly byte[] _room = new byte[MostWaiting * LongestPacket];
    private readonly int[] _lengths = new int[MostWaiting];
    private int _first;

    /// <summary>How many packets wait.</summary>
    public int Count { get; private set; }

    /// <summary>Copies a packet in after the others.</summary>
    /// <returns>False when it is no packet, is longer than one can be, or finds no room.</returns>
    public bool TryAdd(ReadOnlySpan<byte> packet)
    {
        if (packet.Length < BcmPacket.HeaderLength || packet.Length > LongestPacket || Count == MostWaiting)
        {
            return false;
        }

        int at = (_first + Count) % MostWaiting;
        packet.CopyTo(_room.AsSpan(at * LongestPacket, LongestPacket));
        _lengths[at] = packet.Length;
        Count++;
        return true;
    }

    /// <summary>Copies the oldest packet out and forgets it.</summary>
    /// <param name="room">Where it goes: <see cref="LongestPacket"/> bytes.</param>
    /// <returns>Its length; 0 when none waits.</returns>
    public int Take(Span<byte> room)
    {
        if (Count == 0)
        {
            return 0;
        }

        int length = _lengths[_first];
        _room.AsSpan(_first * LongestPacket, length).CopyTo(room);
        _first = (_first + 1) % MostWaiting;
        Count--;
        return length;
    }

    /// <summary>Forgets every packet that waits.</summary>
    public void Clear()
    {
        _first = 0;
        Count = 0;
    }
}
