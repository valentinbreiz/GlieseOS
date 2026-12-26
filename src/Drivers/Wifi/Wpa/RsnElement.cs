using System;

namespace GlieseOS.Drivers.Wifi.Wpa;

/// <summary>
/// The element a beacon says its network's security in (the RSN element), and the one a
/// station answers with when it asks to be associated: a version, the cipher of what is
/// sent to all, the ciphers of what is sent to one, the ways of proving who one is, and
/// two bytes of what each side can do. A station names one of each.
/// </summary>
internal static class RsnElement
{
    /// <summary>The element's number among a beacon's.</summary>
    public const byte Number = 48;

    /// <summary>AES in the mode WPA2 uses it, and a passphrase, as the last of the four bytes that name each.</summary>
    public const byte Aes = 4;
    public const byte Passphrase = 2;

    /// <summary>What an access point can do: frames of management protected, and whether a station must.</summary>
    public const ushort ProtectsManagement = 0x0080;
    public const ushort NeedsManagementProtected = 0x0040;

    private const int SuiteLength = 4;
    private const int HeaderLength = 2;

    /// <summary>The element a station asks with for a network whose access point sent <paramref name="theirs"/>: AES for one, the access point's cipher for all, a passphrase.</summary>
    /// <param name="theirs">The access point's element whole, its number and its length first.</param>
    /// <param name="why">Why the network is none this driver joins, when it is not.</param>
    public static byte[]? Ours(ReadOnlySpan<byte> theirs, out string why)
    {
        why = string.Empty;
        if (theirs.Length < HeaderLength || theirs[0] != Number || theirs[1] != theirs.Length - HeaderLength)
        {
            why = "no element that says its security";
            return null;
        }

        ReadOnlySpan<byte> body = theirs.Slice(HeaderLength);
        int at = 2;
        if (body.Length < at + SuiteLength + 2 || body[0] != 1 || body[1] != 0)
        {
            why = "an element of another version";
            return null;
        }

        // What is sent to all is under one cipher, the access point's choice: AES is the only one known here.
        if (!IsStandard(body, at) || body[at + 3] != Aes)
        {
            why = $"cipher {body[at + 3]} for what is sent to all";
            return null;
        }

        at += SuiteLength;
        if (!Lists(body, ref at, Aes))
        {
            why = "no AES for what is sent to one";
            return null;
        }

        if (!Lists(body, ref at, Passphrase))
        {
            why = "no passphrase";
            return null;
        }

        if (at + 2 <= body.Length && ((body[at] | (body[at + 1] << 8)) & NeedsManagementProtected) != 0)
        {
            why = "frames of management must be protected";
            return null;
        }

        return [Number, 20, 1, 0, 0x00, 0x0F, 0xAC, Aes, 1, 0, 0x00, 0x0F, 0xAC, Aes, 1, 0, 0x00, 0x0F, 0xAC, Passphrase, 0, 0];
    }

    /// <summary>The first element of this number among <paramref name="elements"/>, whole; empty when there is none.</summary>
    public static ReadOnlySpan<byte> In(ReadOnlySpan<byte> elements)
    {
        int at = 0;
        while (at + HeaderLength <= elements.Length)
        {
            int length = HeaderLength + elements[at + 1];
            if (at + length > elements.Length)
            {
                break;
            }

            if (elements[at] == Number)
            {
                return elements.Slice(at, length);
            }

            at += length;
        }

        return default;
    }

    /// <summary>Reads a count and that many names of four bytes, and says whether the standard's own <paramref name="wanted"/> is among them.</summary>
    private static bool Lists(ReadOnlySpan<byte> body, ref int at, byte wanted)
    {
        if (at + 2 > body.Length)
        {
            return false;
        }

        int count = body[at] | (body[at + 1] << 8);
        at += 2;
        bool found = false;
        for (int i = 0; i < count; i++, at += SuiteLength)
        {
            if (at + SuiteLength > body.Length)
            {
                return false;
            }

            found |= IsStandard(body, at) && body[at + 3] == wanted;
        }

        return found;
    }

    private static bool IsStandard(ReadOnlySpan<byte> body, int at)
    {
        return body[at] == 0x00 && body[at + 1] == 0x0F && body[at + 2] == 0xAC;
    }
}
