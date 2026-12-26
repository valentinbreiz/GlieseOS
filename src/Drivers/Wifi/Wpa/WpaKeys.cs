using System;

namespace GlieseOS.Drivers.Wifi.Wpa;

/// <summary>
/// The keys of a network joined with a passphrase, as WPA2 works them out (IEEE 802.11,
/// "RSNA key management"). The passphrase and the network's name give the network's key,
/// the same for every station. That key, the two addresses and a number each side draws
/// give the keys of one station's stay: one to check the messages of the join, one to
/// unwrap what the access point sends in them, and one for the chip to encrypt with.
/// </summary>
internal static class WpaKeys
{
    /// <summary>The lengths of the network's key, of the three keys of a stay together, and of each.</summary>
    public const int MasterLength = 32;
    public const int PairwiseLength = 48;
    public const int CheckKeyLength = 16;
    public const int WrapKeyLength = 16;
    public const int TemporalKeyLength = 16;

    /// <summary>The length of a message's check, and of an address and a nonce.</summary>
    public const int CheckLength = 16;
    public const int AddressLength = 6;
    public const int NonceLength = 32;

    /// <summary>The lengths a passphrase and a network's name may have.</summary>
    public const int ShortestPassphrase = 8;
    public const int LongestPassphrase = 63;
    public const int LongestName = 32;

    /// <summary>How many times the passphrase is hashed over: what makes guessing one slow.</summary>
    private const int Rounds = 4096;

    /// <summary>What the keys of a stay are named when they are worked out.</summary>
    private const string PairwiseLabel = "Pairwise key expansion";

    /// <summary>The network's key from its passphrase and its name (PBKDF2 with HMAC-SHA1).</summary>
    public static byte[] Master(ReadOnlySpan<byte> passphrase, ReadOnlySpan<byte> name)
    {
        HmacSha1 hmac = new(passphrase);
        byte[] master = new byte[MasterLength];
        byte[] last = new byte[HmacSha1.Length];
        byte[] sum = new byte[HmacSha1.Length];
        byte[] number = new byte[4];
        for (int block = 1, at = 0; at < MasterLength; block++, at += HmacSha1.Length)
        {
            number[3] = (byte)block;
            hmac.Add(name);
            hmac.Add(number);
            hmac.Finish(last);
            last.CopyTo(sum, 0);
            for (int round = 1; round < Rounds; round++)
            {
                hmac.Add(last);
                hmac.Finish(last);
                for (int i = 0; i < sum.Length; i++)
                {
                    sum[i] ^= last[i];
                }
            }

            sum.AsSpan(0, Math.Min(sum.Length, MasterLength - at)).CopyTo(master.AsSpan(at));
        }

        Array.Clear(last);
        Array.Clear(sum);
        return master;
    }

    /// <summary>
    /// The keys of one stay, 48 bytes: the key that checks the join's messages, the one that
    /// unwraps what they carry, and the one the chip encrypts with. The two addresses go in
    /// the lower first, and so do the two nonces.
    /// </summary>
    public static byte[] Pairwise(ReadOnlySpan<byte> master, ReadOnlySpan<byte> accessPoint, ReadOnlySpan<byte> station, ReadOnlySpan<byte> theirNonce, ReadOnlySpan<byte> ourNonce)
    {
        byte[] data = new byte[(2 * AddressLength) + (2 * NonceLength)];
        bool stationFirst = IsLower(station, accessPoint);
        (stationFirst ? station : accessPoint).CopyTo(data);
        (stationFirst ? accessPoint : station).CopyTo(data.AsSpan(AddressLength));
        bool oursFirst = IsLower(ourNonce, theirNonce);
        (oursFirst ? ourNonce : theirNonce).CopyTo(data.AsSpan(2 * AddressLength));
        (oursFirst ? theirNonce : ourNonce).CopyTo(data.AsSpan((2 * AddressLength) + NonceLength));
        byte[] keys = new byte[PairwiseLength];
        Stretch(master, PairwiseLabel, data, keys);
        return keys;
    }

    /// <summary>
    /// Bytes from a key, a label and data, as many as asked (the standard's PRF): the check
    /// of the label, a zero, the data and a count, for each count from 0.
    /// </summary>
    public static void Stretch(ReadOnlySpan<byte> key, string label, ReadOnlySpan<byte> data, Span<byte> result)
    {
        HmacSha1 hmac = new(key);
        byte[] labelBytes = new byte[label.Length + 1];
        for (int i = 0; i < label.Length; i++)
        {
            labelBytes[i] = (byte)label[i];
        }

        byte[] check = new byte[HmacSha1.Length];
        byte[] count = new byte[1];
        for (int at = 0; at < result.Length; at += HmacSha1.Length, count[0]++)
        {
            hmac.Add(labelBytes);
            hmac.Add(data);
            hmac.Add(count);
            hmac.Finish(check);
            check.AsSpan(0, Math.Min(check.Length, result.Length - at)).CopyTo(result.Slice(at));
        }

        Array.Clear(check);
    }

    /// <summary>Whether <paramref name="one"/> comes before <paramref name="other"/>, of the same length, read as one number with its high byte first.</summary>
    public static bool IsLower(ReadOnlySpan<byte> one, ReadOnlySpan<byte> other)
    {
        for (int i = 0; i < one.Length; i++)
        {
            if (one[i] != other[i])
            {
                return one[i] < other[i];
            }
        }

        return false;
    }

    /// <summary>The check of a join's message under the key that checks them: its first sixteen bytes.</summary>
    /// <param name="message">The message with its own check at zero.</param>
    public static void Check(ReadOnlySpan<byte> checkKey, ReadOnlySpan<byte> message, Span<byte> check)
    {
        HmacSha1 hmac = new(checkKey);
        byte[] whole = new byte[HmacSha1.Length];
        hmac.Add(message);
        hmac.Finish(whole);
        whole.AsSpan(0, CheckLength).CopyTo(check);
    }
}
