using System;
using System.Security.Cryptography;
using System.Text;
using GlieseOS.Drivers.Crypto;
using GlieseOS.Drivers.Wifi.Wpa;

namespace GlieseOS.Tests;

/// <summary>
/// The arithmetic of a WPA2 join, which the kernel has no library for and so carries its
/// own: each piece against what its standard says it gives, against .NET's own library on
/// bytes of every length, and the whole against an exchange worked out by another program
/// (Python's, in the script that also checks itself against an exchange somebody captured).
/// </summary>
internal static class CryptoChecks
{
    // Worked out by wpa-reference.py, which shares nothing with the code under test.
    private static readonly byte[] s_name = [0x42, 0x65, 0x6E, 0x63, 0x68, 0x2D, 0x48, 0x6F, 0x6D, 0x65];
    private static readonly byte[] s_passphrase = [0x61, 0x20, 0x62, 0x65, 0x6E, 0x63, 0x68, 0x20, 0x70, 0x61, 0x73, 0x73, 0x70, 0x68, 0x72, 0x61, 0x73, 0x65];
    private static readonly byte[] s_accessPoint = [0x02, 0x1A, 0x2B, 0x3C, 0x4D, 0x58];
    private static readonly byte[] s_station = [0x00, 0x90, 0x4C, 0xC5, 0x15, 0x39];
    private static readonly byte[] s_anonce = [0x1E, 0xA6, 0x29, 0xBF, 0x9A, 0x31, 0x70, 0xBB, 0x39, 0xA3, 0x49, 0x84, 0x80, 0xE1, 0xF9, 0x7A, 0xA8, 0xB9, 0x59, 0xF4, 0xB3, 0x41, 0xB8, 0x16, 0xDE, 0xC4, 0x97, 0x12, 0x8C, 0x29, 0x82, 0x9B];
    private static readonly byte[] s_snonce = [0xBD, 0x4C, 0x22, 0x8E, 0x4C, 0xF1, 0x20, 0x52, 0xF4, 0x09, 0xF9, 0x9C, 0x34, 0xA0, 0x3C, 0x51, 0xDC, 0xDE, 0x56, 0x1C, 0x49, 0x10, 0x7C, 0xA4, 0x38, 0x44, 0x01, 0x0B, 0xFE, 0x47, 0x9A, 0x01];
    private static readonly byte[] s_master = [0xC0, 0x57, 0x76, 0xF3, 0xE8, 0x67, 0xAA, 0x45, 0xE7, 0x71, 0x06, 0x25, 0x8A, 0xE0, 0x0E, 0xE0, 0x61, 0x2C, 0xD6, 0x7C, 0x44, 0xD9, 0x1C, 0xAA, 0x50, 0xBB, 0x40, 0x60, 0x44, 0xF2, 0x19, 0x7E];
    private static readonly byte[] s_kck = [0xFC, 0xC8, 0x6D, 0x6E, 0x7A, 0x81, 0xBD, 0xAD, 0x84, 0xCD, 0xB1, 0x63, 0x77, 0x55, 0xCC, 0x35];
    private static readonly byte[] s_kek = [0x73, 0xB2, 0x39, 0x0F, 0x41, 0x0B, 0xC3, 0x6E, 0x9D, 0xDF, 0x91, 0x44, 0xAA, 0xD7, 0x20, 0x10];
    private static readonly byte[] s_tk = [0xB0, 0x44, 0x46, 0x1C, 0x79, 0x5C, 0xF1, 0x54, 0xFA, 0x5E, 0x7F, 0x75, 0xD5, 0xD7, 0xF6, 0xDC];
    private static readonly byte[] s_gtk = [0x80, 0x86, 0x16, 0x83, 0xB2, 0xE3, 0xC0, 0x63, 0xE8, 0xC3, 0xF9, 0xC7, 0x08, 0xBB, 0x5D, 0x52];
    private static readonly byte[] s_plain = [0x30, 0x14, 0x01, 0x00, 0x00, 0x0F, 0xAC, 0x04, 0x01, 0x00, 0x00, 0x0F, 0xAC, 0x04, 0x01, 0x00, 0x00, 0x0F, 0xAC, 0x02, 0x00, 0x00, 0xDD, 0x16, 0x00, 0x0F, 0xAC, 0x01, 0x01, 0x00, 0x80, 0x86, 0x16, 0x83, 0xB2, 0xE3, 0xC0, 0x63, 0xE8, 0xC3, 0xF9, 0xC7, 0x08, 0xBB, 0x5D, 0x52, 0xDD, 0x00];
    private static readonly byte[] s_one = [0x02, 0x03, 0x00, 0x5F, 0x02, 0x00, 0x8A, 0x00, 0x10, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x01, 0x1E, 0xA6, 0x29, 0xBF, 0x9A, 0x31, 0x70, 0xBB, 0x39, 0xA3, 0x49, 0x84, 0x80, 0xE1, 0xF9, 0x7A, 0xA8, 0xB9, 0x59, 0xF4, 0xB3, 0x41, 0xB8, 0x16, 0xDE, 0xC4, 0x97, 0x12, 0x8C, 0x29, 0x82, 0x9B, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00];
    private static readonly byte[] s_two = [0x01, 0x03, 0x00, 0x75, 0x02, 0x01, 0x0A, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x01, 0xBD, 0x4C, 0x22, 0x8E, 0x4C, 0xF1, 0x20, 0x52, 0xF4, 0x09, 0xF9, 0x9C, 0x34, 0xA0, 0x3C, 0x51, 0xDC, 0xDE, 0x56, 0x1C, 0x49, 0x10, 0x7C, 0xA4, 0x38, 0x44, 0x01, 0x0B, 0xFE, 0x47, 0x9A, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x20, 0xE0, 0xC4, 0x4E, 0x2B, 0xF9, 0x98, 0x75, 0xF5, 0x0F, 0x1F, 0x09, 0x02, 0x72, 0x8E, 0x45, 0x00, 0x16, 0x30, 0x14, 0x01, 0x00, 0x00, 0x0F, 0xAC, 0x04, 0x01, 0x00, 0x00, 0x0F, 0xAC, 0x04, 0x01, 0x00, 0x00, 0x0F, 0xAC, 0x02, 0x00, 0x00];
    private static readonly byte[] s_three = [0x02, 0x03, 0x00, 0x97, 0x02, 0x13, 0xCA, 0x00, 0x10, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x02, 0x1E, 0xA6, 0x29, 0xBF, 0x9A, 0x31, 0x70, 0xBB, 0x39, 0xA3, 0x49, 0x84, 0x80, 0xE1, 0xF9, 0x7A, 0xA8, 0xB9, 0x59, 0xF4, 0xB3, 0x41, 0xB8, 0x16, 0xDE, 0xC4, 0x97, 0x12, 0x8C, 0x29, 0x82, 0x9B, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x21, 0x43, 0x65, 0x87, 0xA9, 0xCB, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x25, 0x61, 0x36, 0x69, 0x72, 0xAB, 0x7D, 0xDF, 0x99, 0x85, 0x24, 0xEA, 0xF1, 0xB6, 0xD5, 0x3E, 0x00, 0x38, 0xED, 0xD2, 0xF4, 0xD7, 0xCF, 0xA3, 0x5B, 0x92, 0xC7, 0x5E, 0x87, 0xAE, 0x40, 0xB4, 0x1B, 0x86, 0x51, 0xAB, 0xEE, 0x3A, 0x4D, 0xE9, 0x4F, 0x16, 0x41, 0x7E, 0x02, 0xC7, 0x48, 0x5C, 0x1A, 0xC3, 0xC2, 0xF1, 0x10, 0x4A, 0x5D, 0x19, 0xB7, 0x23, 0x3F, 0xE4, 0x4D, 0xAD, 0x99, 0x15, 0x8B, 0xEE, 0x5B, 0x2E, 0x0A, 0x3B, 0x46, 0xC6, 0x7D, 0x25];
    private static readonly byte[] s_four = [0x01, 0x03, 0x00, 0x5F, 0x02, 0x03, 0x0A, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x02, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x66, 0x3C, 0x59, 0x54, 0x59, 0x83, 0xF6, 0x56, 0xD6, 0x40, 0x84, 0x63, 0x39, 0x76, 0x6F, 0x67, 0x00, 0x00];

    public static void Run()
    {
        Hashes();
        Checks();
        NetworkKeys();
        Blocks();
        WrappedKeys();
        AnExchangeWorkedOutElsewhere();
        Messages();
        ExchangesThatGoWrong();
        Elements();
    }

    internal static byte[] Hex(string text)
    {
        return Convert.FromHexString(text.Replace(" ", string.Empty));
    }

    internal static string Hex(ReadOnlySpan<byte> bytes)
    {
        return Convert.ToHexString(bytes);
    }

    private static byte[] OurSha1(ReadOnlySpan<byte> message, int piece)
    {
        Sha1 hash = new();
        for (int at = 0; at < message.Length; at += piece)
        {
            hash.Add(message.Slice(at, Math.Min(piece, message.Length - at)));
        }

        byte[] result = new byte[Sha1.Length];
        hash.Finish(result);
        return result;
    }

    private static byte[] OurHmac(ReadOnlySpan<byte> key, ReadOnlySpan<byte> message)
    {
        HmacSha1 hmac = new(key);
        hmac.Add(message);
        byte[] result = new byte[HmacSha1.Length];
        hmac.Finish(result);
        return result;
    }

    private static void Hashes()
    {
        Check.Case("SHA-1, against its standard and against .NET's");
        Check.Equal("A9993E364706816ABA3E25717850C26C9CD0D89D", Hex(OurSha1(Encoding.ASCII.GetBytes("abc"), 64)), "\"abc\", the standard's first example");
        Check.Equal("DA39A3EE5E6B4B0D3255BFEF95601890AFD80709", Hex(OurSha1([], 64)), "nothing");
        Check.Equal("84983E441C3BD26EBAAE4AA1F95129E5E54670F1", Hex(OurSha1(Encoding.ASCII.GetBytes("abcdbcdecdefdefgefghfghighijhijkijkljklmklmnlmnomnopnopq"), 64)), "the standard's example of two blocks");
        bool same = true;
        int tried = 0;
        for (int length = 0; length <= 300; length++)
        {
            byte[] message = WifiRig.Bytes(length, (uint)(length + 1));
            byte[] theirs = SHA1.HashData(message);
            foreach (int piece in new[] { 1, 7, 64, 1000 })
            {
                same &= OurSha1(message, piece).AsSpan().SequenceEqual(theirs);
                tried++;
            }
        }

        Check.That(same, $"every length from 0 to 300 bytes, given whole and in pieces of 1, 7 and 64 ({tried} hashes)");
        Sha1 again = new();
        again.Add(Encoding.ASCII.GetBytes("something else first"));
        byte[] thrown = new byte[Sha1.Length];
        again.Finish(thrown);
        again.Reset();
        again.Add(Encoding.ASCII.GetBytes("abc"));
        again.Finish(thrown);
        Check.Equal("A9993E364706816ABA3E25717850C26C9CD0D89D", Hex(thrown), "a hash started over gives what a new one gives");
    }

    private static void Checks()
    {
        Check.Case("A check under a key, against its standard and against .NET's");
        byte[] key = new byte[20];
        Array.Fill(key, (byte)0x0B);
        Check.Equal("B617318655057264E28BC0B6FB378C8EF146BE00", Hex(OurHmac(key, Encoding.ASCII.GetBytes("Hi There"))), "RFC 2202's first example");
        Check.Equal("EFFCDF6AE5EB2FA2D27416D5F184DF9C259A7C79", Hex(OurHmac(Encoding.ASCII.GetBytes("Jefe"), Encoding.ASCII.GetBytes("what do ya want for nothing?"))), "and its second");
        bool same = true;
        int tried = 0;
        foreach (int keyLength in new[] { 0, 1, 16, 20, 32, 63, 64, 65, 100, 200 })
        {
            byte[] k = WifiRig.Bytes(keyLength, (uint)(keyLength + 77));
            foreach (int length in new[] { 0, 1, 55, 56, 64, 99, 121, 500 })
            {
                byte[] message = WifiRig.Bytes(length, (uint)(length + 5));
                same &= OurHmac(k, message).AsSpan().SequenceEqual(HMACSHA1.HashData(k, message));
                tried++;
            }
        }

        Check.That(same, $"keys of 0 to 200 bytes, one longer than a block among them, over messages of 0 to 500 ({tried} checks)");

        // One key, several messages one after the other: what turning a passphrase into a key does thousands of times.
        HmacSha1 many = new(key);
        byte[] result = new byte[HmacSha1.Length];
        bool each = true;
        for (int i = 0; i < 5; i++)
        {
            byte[] message = WifiRig.Bytes(30 + i, (uint)i);
            many.Add(message.AsSpan(0, 10));
            many.Add(message.AsSpan(10));
            many.Finish(result);
            each &= result.AsSpan().SequenceEqual(HMACSHA1.HashData(key, message));
        }

        Check.That(each, "five messages in a row under one key, each given in two pieces");

        byte[] stretched = new byte[64];
        WpaKeys.Stretch(key, "prefix", Encoding.ASCII.GetBytes("Hi There"), stretched);
        Check.Equal("BCD4C650B30B9684951829E0D75F9D54B862175ED9F00606E17D8DA35402FFEE75DF78C3D31E0F889F012120C0862BEB67753E7439AE242EDB8373698356CF5A", Hex(stretched), "bytes stretched from a key, the standard's first example");
        byte[] reference = new byte[75];
        for (int at = 0, count = 0; at < reference.Length; at += 20, count++)
        {
            byte[] labelled = [.. Encoding.ASCII.GetBytes("a label"), 0, .. WifiRig.Bytes(33, 9), (byte)count];
            byte[] piece = HMACSHA1.HashData(key, labelled);
            piece.AsSpan(0, Math.Min(20, reference.Length - at)).CopyTo(reference.AsSpan(at));
        }

        byte[] ours = new byte[75];
        WpaKeys.Stretch(key, "a label", WifiRig.Bytes(33, 9), ours);
        Check.That(ours.AsSpan().SequenceEqual(reference), "and 75 bytes, a length no check ends on, against .NET's checks put end to end");
    }

    private static void NetworkKeys()
    {
        Check.Case("A network's key from its passphrase");
        Check.Equal("F42C6FC52DF0EBEF9EBB4B90B38A5F902E83FE1B135A70E23AED762E9710A12E", Hex(WpaKeys.Master(Encoding.ASCII.GetBytes("password"), Encoding.ASCII.GetBytes("IEEE"))), "the standard's own example: \"password\" on \"IEEE\"");
        bool same = true;
        (string Passphrase, string Name)[] cases =
        [
            ("eight ch", "n"),
            ("a passphrase of sixty-three characters, the longest there can be", "a name of thirty-two bytes, long"),
            ("with spaces and signs: !@#$%^&*()", "Caf\u00e9"),
        ];
        foreach ((string passphrase, string name) in cases)
        {
            byte[] p = Encoding.UTF8.GetBytes(passphrase);
            byte[] n = Encoding.UTF8.GetBytes(name);
            same &= WpaKeys.Master(p, n).AsSpan().SequenceEqual(Rfc2898DeriveBytes.Pbkdf2(p, n, 4096, HashAlgorithmName.SHA1, 32));
        }

        Check.That(same, "the shortest and the longest passphrase and name, and bytes that are no letter, against .NET's");
        Check.That(WpaKeys.Master(s_passphrase, s_name).AsSpan().SequenceEqual(s_master), "the bench's network, against the key Python worked out");

        byte[] keys = WpaKeys.Pairwise(s_master, s_accessPoint, s_station, s_anonce, s_snonce);
        Check.That(keys.AsSpan(0, 16).SequenceEqual(s_kck) && keys.AsSpan(16, 16).SequenceEqual(s_kek) && keys.AsSpan(32, 16).SequenceEqual(s_tk), "the three keys of a stay, against Python's");

        // The lower address and the lower number go first, whichever side they are.
        byte[] swapped = WpaKeys.Pairwise(s_master, s_station, s_accessPoint, s_snonce, s_anonce);
        Check.That(swapped.AsSpan().SequenceEqual(keys), "the same keys whichever side works them out");
        byte[] otherNonce = (byte[])s_snonce.Clone();
        otherNonce[31] ^= 1;
        Check.That(!WpaKeys.Pairwise(s_master, s_accessPoint, s_station, s_anonce, otherNonce).AsSpan().SequenceEqual(keys), "and other keys for another number");
        Check.That(WpaKeys.IsLower([1, 2, 3], [1, 2, 4]) && !WpaKeys.IsLower([1, 2, 4], [1, 2, 3]) && !WpaKeys.IsLower([9, 9], [9, 9]) && WpaKeys.IsLower([0, 0xFF], [1, 0]), "which of two comes first is read from the first byte that differs");
    }

    private static void Blocks()
    {
        Check.Case("AES, a block at a time, against its standard and against .NET's");
        byte[] key = Hex("000102030405060708090A0B0C0D0E0F");
        byte[] block = Hex("00112233445566778899AABBCCDDEEFF");
        Aes128 aes = new(key);
        aes.Encrypt(block);
        Check.Equal("69C4E0D86A7B0430D8CDB78070B4C55A", Hex(block), "the standard's example, encrypted");
        aes.Decrypt(block);
        Check.Equal("00112233445566778899AABBCCDDEEFF", Hex(block), "and decrypted");
        byte[] other = Hex("3243F6A8885A308D313198A2E0370734");
        new Aes128(Hex("2B7E151628AED2A6ABF7158809CF4F3C")).Encrypt(other);
        Check.Equal("3925841D02DC09FBDC118597196A0B32", Hex(other), "the standard's worked example");

        bool same = true;
        for (uint i = 0; i < 200; i++)
        {
            byte[] k = WifiRig.Bytes(16, i + 1000);
            byte[] plain = WifiRig.Bytes(16, i + 2000);
            using Aes theirs = Aes.Create();
            theirs.Key = k;
            byte[] expected = theirs.EncryptEcb(plain, PaddingMode.None);
            byte[] ours = (byte[])plain.Clone();
            Aes128 mine = new(k);
            mine.Encrypt(ours);
            same &= ours.AsSpan().SequenceEqual(expected);
            mine.Decrypt(ours);
            same &= ours.AsSpan().SequenceEqual(plain);
        }

        Check.That(same, "200 keys and blocks, both ways");
        bool threw = false;
        try
        {
            _ = new Aes128(new byte[24]);
        }
        catch (ArgumentException)
        {
            threw = true;
        }

        Check.That(threw, "a key of another length is refused");
    }

    /// <summary>A key wrapped as RFC 3394 says, with .NET's AES: the second opinion on the kernel's.</summary>
    internal static byte[] WrapWithDotNet(byte[] key, byte[] plain)
    {
        using Aes aes = Aes.Create();
        aes.Key = key;
        int n = plain.Length / 8;
        byte[] a = [0xA6, 0xA6, 0xA6, 0xA6, 0xA6, 0xA6, 0xA6, 0xA6];
        byte[] r = (byte[])plain.Clone();
        for (int j = 0; j < 6; j++)
        {
            for (int i = 0; i < n; i++)
            {
                byte[] b = aes.EncryptEcb([.. a, .. r.AsSpan(i * 8, 8)], PaddingMode.None);
                ulong t = (ulong)((n * j) + i + 1);
                for (int k = 0; k < 8; k++)
                {
                    a[k] = (byte)(b[k] ^ (byte)(t >> (8 * (7 - k))));
                }

                b.AsSpan(8, 8).CopyTo(r.AsSpan(i * 8));
            }
        }

        return [.. a, .. r];
    }

    private static void WrappedKeys()
    {
        Check.Case("A key sent under another key");
        byte[] key = Hex("000102030405060708090A0B0C0D0E0F");
        byte[] plain = Hex("00112233445566778899AABBCCDDEEFF");
        byte[] wrapped = AesKeyWrap.Wrap(key, plain);
        Check.Equal("1FA68B0A8112B447AEF34BD8FB5A7B829D3E862371D2CFE5", Hex(wrapped), "RFC 3394's example, wrapped");
        Check.Equal(Hex(plain), Hex(AesKeyWrap.Unwrap(key, wrapped) ?? []), "and unwrapped");
        bool same = true;
        foreach (int length in new[] { 16, 24, 32, 40, 48, 56, 64, 128 })
        {
            byte[] k = WifiRig.Bytes(16, (uint)length);
            byte[] p = WifiRig.Bytes(length, (uint)(length * 3));
            byte[] w = AesKeyWrap.Wrap(k, p);
            same &= w.AsSpan().SequenceEqual(WrapWithDotNet(k, p)) && (AesKeyWrap.Unwrap(k, w) ?? []).AsSpan().SequenceEqual(p);
        }

        Check.That(same, "16 to 128 bytes, against .NET's AES, there and back");
        byte[] wrong = (byte[])key.Clone();
        wrong[0] ^= 1;
        Check.That(AesKeyWrap.Unwrap(wrong, wrapped) is null, "another key unwraps nothing");
        byte[] spoiled = (byte[])wrapped.Clone();
        spoiled[20] ^= 0x10;
        Check.That(AesKeyWrap.Unwrap(key, spoiled) is null, "nor does the right key what was changed on the way");
        Check.That(AesKeyWrap.Unwrap(key, wrapped.AsSpan(0, 23)) is null && AesKeyWrap.Unwrap(key, wrapped.AsSpan(0, 16)) is null && AesKeyWrap.Unwrap(key, []) is null, "what is no whole number of blocks, or too short, is no wrapped key");
        Check.That(AesKeyWrap.Unwrap(key, s_three.AsSpan(99)) is null, "and message 3's keys do not unwrap with a key that is not the stay's");
        Check.That((AesKeyWrap.Unwrap(s_kek, s_three.AsSpan(99)) ?? []).AsSpan().SequenceEqual(s_plain), "they do with the stay's, to what Python wrapped");
    }

    /// <summary>An exchange for the bench's network, with the number Python's station drew.</summary>
    internal static WpaHandshake Exchange(byte[]? theirs = null, byte[]? ours = null)
    {
        byte[] element = Hex("30140100000FAC040100000FAC040100000FAC020000");
        return new WpaHandshake(s_master, s_station, s_accessPoint, ours ?? element, theirs ?? element, s_snonce);
    }

    private static void AnExchangeWorkedOutElsewhere()
    {
        Check.Case("An exchange of keys, against the four messages Python worked out");
        WpaHandshake exchange = Exchange();
        Check.That(exchange.Step == WpaStep.Waiting && !exchange.HasNewKeys && exchange.PairwiseKey.Length == 0, "nothing before the access point's first message");
        byte[]? two = exchange.Take(s_one);
        Check.Equal(Hex(s_two), Hex(two ?? []), "the answer to message 1 is Python's message 2, byte for byte");
        Check.That(exchange.Step == WpaStep.Answered && !exchange.HasNewKeys && exchange.Firsts == 1, "and no key is ready yet");
        byte[]? four = exchange.Take(s_three);
        Check.Equal(Hex(s_four), Hex(four ?? []), "the answer to message 3 is Python's message 4");
        Check.That(exchange.Step == WpaStep.Done && exchange.HasNewKeys && exchange.Thirds == 1 && exchange.Failure is null, "the exchange is done and has keys for the chip");
        Check.Equal(Hex(s_tk), Hex(exchange.PairwiseKey), "the key of what is sent to this station");
        Check.Equal(Hex(s_gtk), Hex(exchange.GroupKey), "the key of what the access point broadcasts");
        Check.Equal(1, exchange.GroupIndex, "which of the access point's keys it is");
        Check.Equal("21436587A9CB", Hex(exchange.GroupSequence), "where the access point is in its count");
        exchange.KeysGiven();
        Check.That(!exchange.HasNewKeys, "once given, the keys are not new");

        // A packet shorter than sixty bytes is filled up on the way: what follows the message is not it.
        exchange = Exchange();
        byte[] filled = [.. s_one, 0, 0, 0, 0, 0, 0, 0];
        Check.Equal(Hex(s_two), Hex(exchange.Take(filled) ?? []), "a first message with bytes after it is answered the same");
    }

    /// <summary>An access point's message for the bench's network, with what a check wants changed in it before it is signed.</summary>
    internal static byte[] FromAccessPoint(ushort information, ulong replay, byte[] nonce, byte[] carried, bool wrap = true, byte[]? sequence = null, ushort keyLength = 16, byte[]? signWith = null)
    {
        byte[] data = wrap && carried.Length != 0 ? WrapWithDotNet(s_kek, carried) : carried;
        byte[] message = new byte[99 + data.Length];
        message[0] = 2;
        message[1] = 3;
        message[2] = (byte)((message.Length - 4) >> 8);
        message[3] = (byte)(message.Length - 4);
        message[4] = 2;
        message[5] = (byte)(information >> 8);
        message[6] = (byte)information;
        message[7] = (byte)(keyLength >> 8);
        message[8] = (byte)keyLength;
        for (int i = 0; i < 8; i++)
        {
            message[9 + i] = (byte)(replay >> (8 * (7 - i)));
        }

        nonce.CopyTo(message, 17);
        (sequence ?? new byte[8]).CopyTo(message, 65);
        message[97] = (byte)(data.Length >> 8);
        message[98] = (byte)data.Length;
        data.CopyTo(message, 99);
        if ((information & 0x0100) != 0)
        {
            HMACSHA1.HashData(signWith ?? s_kck, message).AsSpan(0, 16).CopyTo(message.AsSpan(81));
        }

        return message;
    }

    /// <summary>What message 3 carries for the bench's network: the access point's element, then its key for what it broadcasts, filled up.</summary>
    internal static byte[] Carried(byte[]? element = null, byte[]? groupKey = null, byte flags = 1)
    {
        byte[] key = groupKey ?? s_gtk;
        byte[] plain = [.. element ?? Hex("30140100000FAC040100000FAC040100000FAC020000"), 0xDD, (byte)(6 + key.Length), 0x00, 0x0F, 0xAC, 0x01, flags, 0x00, .. key];
        int fill = (8 - (plain.Length % 8)) % 8;
        byte[] filled = new byte[plain.Length + fill];
        plain.CopyTo(filled, 0);
        if (fill != 0)
        {
            filled[plain.Length] = 0xDD;
        }

        return filled;
    }

    private const ushort First = 0x008A;
    private const ushort Third = 0x13CA;

    private static void Messages()
    {
        Check.Case("Messages an access point sends again, late or out of turn");
        WpaHandshake exchange = Exchange();
        byte[]? two = exchange.Take(FromAccessPoint(First, 1, s_anonce, []));
        byte[]? again = exchange.Take(FromAccessPoint(First, 2, s_anonce, []));
        Check.That(two is not null && again is not null && again[16] == 2 && two[16] == 1, "a first message sent again is answered again, with its own count");
        Check.That(two!.AsSpan(17, 32).SequenceEqual(again!.AsSpan(17, 32)), "and with the same number of the station's");
        Check.Equal(2, exchange.Firsts, "both are counted");

        // With the key's name in it, as some access points send it.
        exchange = Exchange();
        byte[] named = [0xDD, 0x14, 0x00, 0x0F, 0xAC, 0x04, .. new byte[16]];
        Check.Equal(Hex(s_two), Hex(exchange.Take(FromAccessPoint(First, 1, s_anonce, named, wrap: false)) ?? []), "a first message that carries the key's name is answered as one that does not");

        byte[]? four = exchange.Take(FromAccessPoint(Third, 2, s_anonce, Carried()));
        Check.That(four is not null && exchange.Step == WpaStep.Done && exchange.HasNewKeys, "the keys come");
        exchange.KeysGiven();
        byte[]? fourAgain = exchange.Take(FromAccessPoint(Third, 3, s_anonce, Carried()));
        Check.That(fourAgain is not null && fourAgain[16] == 3 && exchange.Thirds == 2, "the keys sent again, by an access point that did not get the last message, are answered again");
        Check.That(!exchange.HasNewKeys, "and are not given to the chip a second time: its count of what it sent would start over");
        Check.That(exchange.Take(FromAccessPoint(Third, 3, s_anonce, Carried())) is null && exchange.LastPassedOver == "an old count", "the same message a second time is passed over");
        Check.That(exchange.Take(FromAccessPoint(Third, 2, s_anonce, Carried())) is null, "and so is an older one");
        Check.That(exchange.Take(FromAccessPoint(First, 9, s_anonce, [])) is null && exchange.LastPassedOver.Contains("after the keys"), "a first message once the keys are in is not followed");
        Check.Equal(3, exchange.PassedOver, "each is counted");

        // Another number in a new first message: the keys are worked out again from it.
        exchange = Exchange();
        exchange.Take(FromAccessPoint(First, 1, s_anonce, []));
        byte[] newer = (byte[])s_anonce.Clone();
        newer[0] ^= 0x55;
        byte[]? answer = exchange.Take(FromAccessPoint(First, 2, newer, []));
        byte[] keys = WpaKeys.Pairwise(s_master, s_accessPoint, s_station, newer, s_snonce);
        byte[] zeroed = (byte[])answer!.Clone();
        Array.Clear(zeroed, 81, 16);
        Check.That(HMACSHA1.HashData(keys.AsSpan(0, 16), zeroed).AsSpan(0, 16).SequenceEqual(answer.AsSpan(81, 16)), "a first message with another number is answered with a check made of that number");
        Check.That(exchange.Take(FromAccessPoint(Third, 3, s_anonce, Carried())) is null && exchange.Step == WpaStep.Answered, "and keys checked with the number before are passed over");

        Check.Case("What is no message of a WPA2 join");
        exchange = Exchange();
        Check.That(exchange.Take(FromAccessPoint(Third, 1, s_anonce, Carried())) is null && exchange.LastPassedOver.Contains("before a first"), "keys before any first message");
        Check.That(exchange.Take([2, 3, 0]) is null && exchange.LastPassedOver == "3 bytes", "three bytes");
        Check.That(exchange.Take([2, 0, 0, 5, 1, 1, 0, 5, 1]) is null && exchange.LastPassedOver == "kind 0", "a message of another kind, which asks who the station is");
        byte[] cut = FromAccessPoint(First, 1, s_anonce, []);
        Check.That(exchange.Take(cut.AsSpan(0, 98)) is null && exchange.LastPassedOver == "length 99 in 98", "a message cut short");
        byte[] older = FromAccessPoint(First, 1, s_anonce, []);
        older[4] = 254;
        Check.That(exchange.Take(older) is null && exchange.LastPassedOver == "descriptor 254", "a message of the first WPA");
        byte[] longData = FromAccessPoint(First, 1, s_anonce, []);
        longData[98] = 1;
        Check.That(exchange.Take(longData) is null && exchange.LastPassedOver == "carries 1 in 99", "a message that says it carries more than it has");
        Check.That(exchange.Take(FromAccessPoint(0x0089, 1, s_anonce, [])) is null && exchange.LastPassedOver == "version 1", "a message made with the first WPA's arithmetic");
        Check.That(exchange.Take(FromAccessPoint(0x008B, 1, s_anonce, [])) is null && exchange.LastPassedOver == "version 3", "one made with a newer arithmetic");
        Check.That(exchange.Take(FromAccessPoint(0x0082, 1, s_anonce, [])) is null && exchange.LastPassedOver == "information 82", "a message about what is broadcast, which comes later in a stay");
        Check.That(exchange.Take(FromAccessPoint(0x000A, 1, s_anonce, [])) is null, "one that asks for no answer");
        Check.That(exchange.Take(FromAccessPoint(0x088A, 1, s_anonce, [])) is null && exchange.Take(FromAccessPoint(0x048A, 1, s_anonce, [])) is null, "a request and a report of an error, which a station sends and does not take");
        Check.That(exchange.Take(FromAccessPoint(0x00CA, 1, s_anonce, [])) is null, "a first message that tells to install a key");
        Check.That(exchange.Step == WpaStep.Waiting && exchange.Firsts == 0 && exchange.PassedOver == 13, "none of them moved the exchange");
        Check.Equal(Hex(s_two), Hex(exchange.Take(s_one) ?? []), "and a real first message after them is answered");
    }

    private static void ExchangesThatGoWrong()
    {
        Check.Case("Keys that do not check, and what ends a join");
        WpaHandshake exchange = Exchange();
        exchange.Take(s_one);
        byte[] spoiled = (byte[])s_three.Clone();
        spoiled[90] ^= 1;
        Check.That(exchange.Take(spoiled) is null && exchange.LastPassedOver == "a check that fails" && exchange.Step == WpaStep.Answered, "keys whose check fails are passed over, and the exchange goes on");
        byte[] changed = (byte[])s_three.Clone();
        changed[120] ^= 1;
        Check.That(exchange.Take(changed) is null && exchange.LastPassedOver == "a check that fails", "so are keys changed on the way");
        Check.That(exchange.Take(FromAccessPoint(Third, 2, s_anonce, Carried(), signWith: new byte[16])) is null && exchange.Step == WpaStep.Answered, "and keys signed by who does not have the passphrase");
        byte[] otherNumber = (byte[])s_anonce.Clone();
        otherNumber[5] ^= 1;
        Check.That(exchange.Take(FromAccessPoint(Third, 2, otherNumber, Carried())) is null && exchange.LastPassedOver.Contains("another number"), "keys with another number than the first message's are passed over");
        Check.That(exchange.Take(s_three) is not null && exchange.Step == WpaStep.Done, "the real ones are still taken after all that");

        const ushort notWrapped = Third & ~0x1000;
        Ends(FromAccessPoint(notWrapped, 2, s_anonce, Carried(), wrap: false), "unwrapped", "keys that come unwrapped");
        Ends(FromAccessPoint(notWrapped, 2, s_anonce, Carried()), "unwrapped", "and keys wrapped that are said not to be");
        Ends(FromAccessPoint(Third, 2, s_anonce, Carried(), wrap: false), "do not unwrap", "keys said to be wrapped that are not");
        byte[] wrapped = FromAccessPoint(Third, 2, s_anonce, Carried());
        Ends(FromAccessPoint(Third, 2, s_anonce, wrapped.AsSpan(99, 47).ToArray(), wrap: false), "do not unwrap", "keys of a length nothing wrapped has");
        Ends(FromAccessPoint(Third, 2, s_anonce, WrapWithDotNet(new byte[16], Carried()), wrap: false), "do not unwrap", "keys wrapped under another key");

        byte[] weaker = Hex("30140100000FAC020100000FAC020100000FAC020000");
        Ends(FromAccessPoint(Third, 2, s_anonce, Carried(element: weaker)), "not its beacon's (22 bytes for 22, 02 for 04 at 7)", "an access point that says other security than its beacon did");
        byte[] withMore = Hex("30140100000FAC040100000FAC040100000FAC020C00");
        Ends(FromAccessPoint(Third, 2, s_anonce, Carried(element: withMore)), "not its beacon's (22 bytes for 22, 0C for 00 at 20)", "or the same with one bit more of what it can do");
        byte[] noElement = [0xDD, 0x16, 0x00, 0x0F, 0xAC, 0x01, 0x01, 0x00, .. s_gtk];
        Ends(FromAccessPoint(Third, 2, s_anonce, noElement), "not its beacon's (0 bytes for 22)", "or says nothing of its security");
        Ends(FromAccessPoint(Third, 2, s_anonce, [.. Hex("30140100000FAC040100000FAC040100000FAC020000"), 0xDD, 0]), "no key", "keys with no key for what is broadcast");
        Ends(FromAccessPoint(Third, 2, s_anonce, Carried(groupKey: new byte[32])), "32 bytes", "a key of the first WPA's length for what is broadcast");
        Ends(FromAccessPoint(Third, 2, s_anonce, Carried(groupKey: new byte[5])), "5 bytes", "one of the oldest encryption's length");
        Ends(FromAccessPoint(Third, 2, s_anonce, Carried(), keyLength: 32), "32 bytes", "keys said to be of another length for what is sent to one");

        // What an access point may put in besides: an element of its own before, a key that is another's, filling.
        exchange = Exchange();
        exchange.Take(s_one);
        byte[] busy = [.. Hex("30140100000FAC040100000FAC040100000FAC020000"), 0xDD, 0x08, 0x00, 0x50, 0xF2, 0x01, 0x01, 0x00, 0x00, 0x00, 0xDD, 0x06, 0x00, 0x50, 0xF2, 0x02, 0x01, 0x00, 0xDD, 0x0E, 0x00, 0x0F, 0xAC, 0x09, 4, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0xDD, 0x16, 0x00, 0x0F, 0xAC, 0x01, 0x02, 0x00, .. s_gtk];
        byte[] padded = new byte[(busy.Length + 7) / 8 * 8];
        busy.CopyTo(padded, 0);
        if (padded.Length != busy.Length)
        {
            padded[busy.Length] = 0xDD;
        }

        Check.That(exchange.Take(FromAccessPoint(Third, 2, s_anonce, padded, sequence: [9, 8, 7, 6, 5, 4, 3, 2])) is not null && exchange.GroupIndex == 2 && exchange.GroupKey.AsSpan().SequenceEqual(s_gtk), "the key for what is broadcast is found among other things, with its own number");
        Check.Equal("090807060504", Hex(exchange.GroupSequence), "and the first six bytes of the count go with it");

        // The bit that says the access point sends with the key is no part of the key's number.
        exchange = Exchange();
        exchange.Take(s_one);
        Check.That(exchange.Take(FromAccessPoint(Third, 2, s_anonce, Carried(flags: 0x05))) is not null && exchange.GroupIndex == 1, "the key's number is the two low bits of its flags");

        // What follows a message in its packet is no part of it.
        exchange = Exchange();
        exchange.Take(s_one);
        byte[] followed = [.. s_three, 0, 0, 0, 0, 0];
        Check.Equal(Hex(s_four), Hex(exchange.Take(followed) ?? []), "keys with bytes after them in their packet check and are answered the same");

        // An exchange that ended takes nothing more.
        exchange = Exchange();
        exchange.Take(s_one);
        exchange.Take(FromAccessPoint(Third, 2, s_anonce, Carried(element: weaker)));
        Check.That(exchange.Step == WpaStep.Failed && exchange.Take(FromAccessPoint(Third, 3, s_anonce, Carried())) is null && !exchange.HasNewKeys && exchange.PairwiseKey.Length == 0, "an exchange that ended takes no keys afterwards, real ones with a newer count included");
        Check.That(exchange.Take(FromAccessPoint(First, 4, s_anonce, [])) is null && exchange.Step == WpaStep.Failed, "nor a first message");
    }

    private static void Ends(byte[] third, string mentions, string what)
    {
        WpaHandshake exchange = Exchange();
        exchange.Take(s_one);
        byte[]? answer = exchange.Take(third);
        bool ended = answer is null && exchange.Step == WpaStep.Failed && !exchange.HasNewKeys && exchange.Failure is not null && exchange.Failure.Contains(mentions);
        Check.That(ended, ended ? $"{what}: \"{exchange.Failure}\"" : $"{what}: expected the join to end on \"{mentions}\", got {exchange.Step} \"{exchange.Failure}\" \"{exchange.LastPassedOver}\"");
    }

    private static void Elements()
    {
        Check.Case("The element a station asks with");
        byte[] theirs = Hex("30140100000FAC040100000FAC040100000FAC020000");
        byte[]? ours = RsnElement.Ours(theirs, out string why);
        Check.Equal("30140100000FAC040100000FAC040100000FAC020000", Hex(ours ?? []), "for a plain WPA2 network: AES, a passphrase, nothing more");
        Check.Equal(string.Empty, why, "with nothing to say against it");
        ours = RsnElement.Ours(Hex("301C0100000FAC040200000FAC02000FAC040200000FAC08000FAC028000"), out why);
        Check.Equal("30140100000FAC040100000FAC040100000FAC020000", Hex(ours ?? []), "the same for one that offers the first WPA's cipher and WPA3 beside");
        ours = RsnElement.Ours(Hex("30260100000FAC040100000FAC040100000FAC028C000100000102030405060708090A0B0C0D0E0F"), out why);
        Check.That(ours is not null, "and for one whose element goes on after what it can do");
        ours = RsnElement.Ours(Hex("30120100000FAC040100000FAC040100000FAC02"), out why);
        Check.That(ours is not null, "or stops before it");
        Refused("30140100000FAC020100000FAC040100000FAC020000", "cipher 2", "the first WPA's cipher for what is sent to all");
        Refused("30140100000FAC040100000FAC020100000FAC020000", "no AES", "no AES for what is sent to one");
        Refused("30140100000FAC040100000FAC040100000FAC080000", "no passphrase", "WPA3 alone");
        Refused("30140100000FAC040100000FAC040100000FAC014000", "no passphrase", "an account");
        Refused("30140100000FAC040100000FAC040100000FAC02C000", "must be protected", "frames of management that must be protected");
        Refused("3014010000409604010000409604010000409602 0000", "cipher", "ciphers that are another maker's");
        Refused("30140200000FAC040100000FAC040100000FAC020000", "another version", "another version of the element");
        Refused("30140100000FAC040100000FAC040900000FAC020000", "no passphrase", "a count of ways that goes past the element's end");
        Refused("30060100000FAC04", "another version", "an element that stops after its first cipher");
        Refused("30140100000FAC040100000FAC040100000FAC0200", "no element", "an element whose length is not its own");
        Refused("DD140100000FAC040100000FAC040100000FAC020000", "no element", "an element of another number");
        Refused(string.Empty, "no element", "none at all");

        byte[] beacon = [0, 4, 1, 2, 3, 4, 1, 4, 0x82, 0x84, 0x8B, 0x96, .. theirs, 221, 3, 1, 2, 3];
        Check.Equal(Hex(theirs), Hex(RsnElement.In(beacon)), "the element is found among a beacon's, whole");
        Check.That(RsnElement.In(beacon.AsSpan(0, 12)).IsEmpty && RsnElement.In(beacon.AsSpan(0, 20)).IsEmpty && RsnElement.In([]).IsEmpty, "and not when there is none or the elements stop in the middle of it");
    }

    private static void Refused(string element, string mentions, string what)
    {
        byte[]? ours = RsnElement.Ours(Hex(element), out string why);
        bool right = ours is null && why.Contains(mentions);
        Check.That(right, right ? $"{what}: \"{why}\"" : $"{what}: expected a refusal that mentions \"{mentions}\", got \"{why}\"");
    }
}
