using System;
using System.Linq;
using System.Security.Cryptography;
using GlieseOS.Drivers.Crypto;

namespace GlieseOS.Tests;

/// <summary>The kernel's own arithmetic of a pairing against figures of the standards and against .NET's, which is OpenSSL's.</summary>
internal static class CryptoChecks
{
    public static void Run()
    {
        Checksums();
        Points();
        Agreements();
        Refused();
    }

    private static void Checksums()
    {
        Check.Case("The check of a message, on the four examples of RFC 4493 and on two lengths OpenSSL made it of");
        byte[] key = Convert.FromHexString("2B7E151628AED2A6ABF7158809CF4F3C");
        byte[] message = Convert.FromHexString("6BC1BEE22E409F96E93D7E117393172AAE2D8A571E03AC9C9EB76FAC45AF8E5130C81C46A35CE411E5FBC1191A0A52EFF69F2445DF4F9B17AD2B417BE66C3710");
        (int Length, string Mac)[] examples =
        [
            (0, "BB1D6929E95937287FA37D129B756746"),
            (16, "070A16B46B4D4144F79BDD9DD04A287C"),
            (40, "DFA66747DE9AE63030CA32611497C827"),
            (64, "51F0BEBF7E3B9D92FC49741779363CFE"),
            (15, "F212D4C2154C8766DE60C18C98FA0C93"),
            (31, "8A157ACFF517D21BCD6AB65CD014CC70"),
        ];
        foreach ((int length, string expected) in examples)
        {
            byte[] mac = new byte[AesCmac.Length];
            AesCmac.Compute(key, message.AsSpan(0, length), mac);
            Check.Equal(expected, Convert.ToHexString(mac), $"{length} bytes");
        }
    }

    private static void Points()
    {
        Check.Case("The points numbers make, against .NET's");
        int same = 0;
        for (int i = 0; i < 200; i++)
        {
            byte[] secret = i < 20 ? Small(i + 1) : i < 40 ? NearOrder(i - 19) : RandomNumberGenerator.GetBytes(P256.Length);
            byte[] x = new byte[P256.Length];
            byte[] y = new byte[P256.Length];
            if (!P256.TryMakePoint(secret, x, y))
            {
                continue;
            }

            using ECDsa theirs = ECDsa.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, D = secret });
            ECParameters expected = theirs.ExportParameters(false);
            same += x.AsSpan().SequenceEqual(expected.Q.X) && y.AsSpan().SequenceEqual(expected.Q.Y) ? 1 : 0;
        }

        Check.Equal(200, same, "the same points for 200 numbers, the lowest and the highest among them");
    }

    private static void Agreements()
    {
        Check.Case("The secrets agreed on, against .NET's");
        int same = 0;
        for (int i = 0; i < 200; i++)
        {
            byte[] secret = RandomNumberGenerator.GetBytes(P256.Length);
            byte[] x = new byte[P256.Length];
            byte[] y = new byte[P256.Length];
            byte[] shared = new byte[P256.Length];
            using ECDiffieHellman theirs = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
            ECPoint point = theirs.ExportParameters(false).Q;
            if (!P256.TryMakePoint(secret, x, y) || !P256.TryAgree(secret, point.X, point.Y, shared))
            {
                continue;
            }

            using ECDiffieHellman ours = ECDiffieHellman.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = new ECPoint { X = x, Y = y } });
            same += shared.AsSpan().SequenceEqual(theirs.DeriveRawSecretAgreement(ours.PublicKey)) ? 1 : 0;
        }

        Check.Equal(200, same, "the same secret on both sides, 200 times");
    }

    private static void Refused()
    {
        Check.Case("Numbers and points that must not be used");
        byte[] x = new byte[P256.Length];
        byte[] y = new byte[P256.Length];
        byte[] shared = new byte[P256.Length];
        byte[] order = NearOrder(0);
        Check.That(!P256.TryMakePoint(new byte[P256.Length], x, y), "zero");
        Check.That(!P256.TryMakePoint(order, x, y), "the curve's order");
        Check.That(!P256.TryMakePoint(Enumerable.Repeat((byte)0xFF, P256.Length).ToArray(), x, y), "the highest of 32 bytes");

        byte[] secret = Small(77);
        Check.That(P256.TryMakePoint(Small(5), x, y) && P256.TryAgree(secret, x, y, shared), "a point of the curve is taken");
        int taken = 0;
        for (int bit = 0; bit < 8 * P256.Length; bit++)
        {
            byte[] bent = (byte[])y.Clone();
            bent[bit / 8] ^= (byte)(1 << (bit % 8));
            taken += P256.TryAgree(secret, x, bent, shared) ? 1 : 0;
        }

        Check.Equal(0, taken, "none beside it is, one bit of its height changed");
        Check.That(!P256.TryAgree(secret, new byte[P256.Length], new byte[P256.Length], shared), "nor the point (0, 0)");

        // p names the same place as 0, where the curve has a point.
        byte[] prime = Convert.FromHexString("FFFFFFFF00000001000000000000000000000000FFFFFFFFFFFFFFFFFFFFFFFF");
        byte[] overZero = Convert.FromHexString("66485C780E2F83D72433BD5D84A06BB6541C2AF31DAE871728BF856A174F93F4");
        Check.That(P256.TryAgree(secret, new byte[P256.Length], overZero, shared), "the point over 0 is one");
        Check.That(!P256.TryAgree(secret, prime, overZero, shared), "but not written as over p");
    }

    private static byte[] Small(int value)
    {
        byte[] number = new byte[P256.Length];
        number[^1] = (byte)value;
        return number;
    }

    /// <summary>A number a little under the curve's order.</summary>
    private static byte[] NearOrder(int under)
    {
        byte[] number = Convert.FromHexString("FFFFFFFF00000000FFFFFFFFFFFFFFFFBCE6FAADA7179E84F3B9CAC2FC632551");
        number[^1] -= (byte)under;
        return number;
    }
}
