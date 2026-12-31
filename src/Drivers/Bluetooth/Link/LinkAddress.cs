using System;

namespace GlieseOS.Drivers.Bluetooth.Link;

/// <summary>What a device is called on the air.</summary>
/// <param name="IsRandom">Whether it was drawn, or is one its maker was given.</param>
/// <param name="Bytes">Its 6 bytes, the lowest first, as they go over the line.</param>
internal sealed record LinkAddress(bool IsRandom, byte[] Bytes)
{
    public const int Length = 6;

    /// <summary>Writes it as a pairing mixes it in: its kind, then its bytes, the highest first.</summary>
    public void Write(Span<byte> into)
    {
        into[0] = IsRandom ? (byte)1 : (byte)0;
        for (int i = 0; i < Length; i++)
        {
            into[1 + i] = Bytes[Length - 1 - i];
        }
    }

    public override string ToString()
    {
        return $"{Bytes[5]:X2}:{Bytes[4]:X2}:{Bytes[3]:X2}:{Bytes[2]:X2}:{Bytes[1]:X2}:{Bytes[0]:X2}";
    }
}
