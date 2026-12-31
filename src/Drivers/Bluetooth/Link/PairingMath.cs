using System;
using GlieseOS.Drivers.Crypto;

namespace GlieseOS.Drivers.Bluetooth.Link;

/// <summary>
/// The three functions a pairing with "secure connections" is made of (the Core Specification,
/// volume 3, part H, 2.2.6 to 2.2.8, where they are f4, f5 and f6). Every number is written
/// with its highest byte first.
/// </summary>
internal static class PairingMath
{
    public const int NumberLength = 16;
    public const int KeyLength = 16;

    /// <summary>A device's kind of address and its address.</summary>
    public const int AddressLength = 1 + LinkAddress.Length;

    /// <summary>What a device can show and be told: three bytes.</summary>
    public const int AbilityLength = 3;

    private static readonly byte[] s_salt = [0x6C, 0x88, 0x83, 0x91, 0xAA, 0xF5, 0xA5, 0x38, 0x60, 0x37, 0x0B, 0xDB, 0x5A, 0x60, 0x83, 0xBE];

    /// <summary>What a device promises before it tells the number it drew: it cannot change it afterwards.</summary>
    /// <param name="first">The half of its own point that both devices know.</param>
    /// <param name="second">The other's.</param>
    /// <param name="bit">The bit of the code this promise is about.</param>
    public static void Promise(ReadOnlySpan<byte> first, ReadOnlySpan<byte> second, ReadOnlySpan<byte> drawn, byte bit, Span<byte> promise)
    {
        Span<byte> message = stackalloc byte[(2 * P256.Length) + 1];
        first.CopyTo(message);
        second.CopyTo(message[P256.Length..]);
        message[^1] = bit;
        AesCmac.Compute(drawn, message, promise);
    }

    /// <summary>Makes the two keys out of the secret both devices found.</summary>
    /// <param name="check">Gets the key the pairing ends with.</param>
    /// <param name="link">Gets the key the link is encrypted with, from then on.</param>
    public static void Keys(
        ReadOnlySpan<byte> secret,
        ReadOnlySpan<byte> phoneNumber,
        ReadOnlySpan<byte> watchNumber,
        LinkAddress phone,
        LinkAddress watch,
        Span<byte> check,
        Span<byte> link)
    {
        Span<byte> key = stackalloc byte[KeyLength];
        AesCmac.Compute(s_salt, secret, key);

        Span<byte> message = stackalloc byte[1 + 4 + (2 * NumberLength) + (2 * AddressLength) + 2];
        message[0] = 0;
        "btle"u8.CopyTo(message[1..]);
        phoneNumber.CopyTo(message[5..]);
        watchNumber.CopyTo(message[(5 + NumberLength)..]);
        phone.Write(message[(5 + (2 * NumberLength))..]);
        watch.Write(message[(5 + (2 * NumberLength) + AddressLength)..]);

        // The length of what is made, in bits.
        message[^2] = 1;
        message[^1] = 0;
        AesCmac.Compute(key, message, check);
        message[0] = 1;
        AesCmac.Compute(key, message, link);
    }

    /// <summary>What each device shows the other at the end, that both saw the same pairing.</summary>
    public static void Proof(
        ReadOnlySpan<byte> check,
        ReadOnlySpan<byte> own,
        ReadOnlySpan<byte> other,
        ReadOnlySpan<byte> code,
        ReadOnlySpan<byte> abilities,
        LinkAddress from,
        LinkAddress to,
        Span<byte> proof)
    {
        Span<byte> message = stackalloc byte[(3 * NumberLength) + AbilityLength + (2 * AddressLength)];
        own.CopyTo(message);
        other.CopyTo(message[NumberLength..]);
        code.CopyTo(message[(2 * NumberLength)..]);
        abilities.CopyTo(message[(3 * NumberLength)..]);
        from.Write(message[((3 * NumberLength) + AbilityLength)..]);
        to.Write(message[((3 * NumberLength) + AbilityLength + AddressLength)..]);
        AesCmac.Compute(check, message, proof);
    }
}
