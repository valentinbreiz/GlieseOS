using System;
using System.Buffers.Binary;

namespace GlieseOS.Drivers.Crypto;

/// <summary>
/// The agreement of two devices on a secret over the curve P-256 (FIPS 186, SP 800-56A): each
/// draws a number, tells the other the point it makes of it, and both find the same point,
/// which who only heard them does not. A Bluetooth pairing starts with it.
/// <para>
/// A point is added to another with formulas that hold for any two points of the curve
/// (Renes, Costello and Batina, 2015, algorithm 4), so there is no case apart to look for, and
/// a number is gone through by the same steps whatever its bits.
/// </para>
/// </summary>
internal static class P256
{
    /// <summary>The length of a drawn number, of each half of a point and of the secret, the highest byte first.</summary>
    public const int Length = P256Number.ByteLength;

    /// <summary>How many points a number can make, its highest 64 bits first. A drawn number is under it.</summary>
    private static readonly ulong[] s_order = [0xFFFFFFFF00000000, 0xFFFFFFFFFFFFFFFF, 0xBCE6FAADA7179E84, 0xF3B9CAC2FC632551];

    private static readonly P256Number s_b = Read("5AC635D8AA3A93E7B3EBBD55769886BC651D06B0CC53B0F63BCE3C3E27D2604B");
    private static readonly P256Number s_startX = Read("6B17D1F2E12C4247F8BCE6E563A440F277037D812DEB33A0F4A13945D898C296");
    private static readonly P256Number s_startY = Read("4FE342E2FE1A7F9B8EE7EB4A7C0F9E162BCE33576B315ECECBB6406837BF51F5");

    /// <summary>Makes the point of a drawn number, which the other device is told.</summary>
    /// <param name="secret">32 random bytes.</param>
    /// <returns>False for a number that cannot be used: another is to be drawn. It is one in four billion.</returns>
    public static bool TryMakePoint(ReadOnlySpan<byte> secret, Span<byte> x, Span<byte> y)
    {
        return IsUsable(secret) && TryMultiply(secret, s_startX, s_startY, x, y);
    }

    /// <summary>Finds the secret two devices share.</summary>
    /// <param name="secret">The number this device drew.</param>
    /// <param name="theirX">The point the other told.</param>
    /// <param name="shared">Gets the secret.</param>
    /// <returns>False when what the other told is no point of the curve: with one that is not, it could learn the number.</returns>
    public static bool TryAgree(ReadOnlySpan<byte> secret, ReadOnlySpan<byte> theirX, ReadOnlySpan<byte> theirY, Span<byte> shared)
    {
        Span<byte> y = stackalloc byte[Length];
        return P256Number.TryRead(theirX, out P256Number pointX)
            && P256Number.TryRead(theirY, out P256Number pointY)
            && IsOnCurve(pointX, pointY)
            && IsUsable(secret)
            && TryMultiply(secret, pointX, pointY, shared, y);
    }

    /// <summary>Whether y² = x³ - 3x + b.</summary>
    private static bool IsOnCurve(in P256Number x, in P256Number y)
    {
        P256Number right = (((x * x) - P256Number.One - P256Number.One - P256Number.One) * x) + s_b;
        return ((y * y) - right).IsZero;
    }

    /// <summary>Whether a number is neither zero nor too high.</summary>
    private static bool IsUsable(ReadOnlySpan<byte> number)
    {
        ulong any = 0;
        ulong borrow = 0;
        for (int i = s_order.Length - 1; i >= 0; i--)
        {
            ulong part = BinaryPrimitives.ReadUInt64BigEndian(number[(8 * i)..]);
            any |= part;
            borrow = part < s_order[i] || (part == s_order[i] && borrow != 0) ? 1UL : 0;
        }

        return any != 0 && borrow != 0;
    }

    /// <summary>A point added to itself as many times as a number says.</summary>
    /// <returns>False when nothing is left, which the points of this curve do not do with a number under its order.</returns>
    private static bool TryMultiply(ReadOnlySpan<byte> number, in P256Number pointX, in P256Number pointY, Span<byte> x, Span<byte> y)
    {
        // Two points a step apart, of which each bit doubles one and adds the other to it.
        Point low = new(default, P256Number.One, default);
        Point high = new(pointX, pointY, P256Number.One);
        ulong swapped = 0;
        for (int bit = (8 * Length) - 1; bit >= 0; bit--)
        {
            ulong set = (ulong)(number[Length - 1 - (bit / 8)] >> (bit % 8)) & 1;
            Point.Swap(ref low, ref high, 0 - (set ^ swapped));
            swapped = set;
            high = Point.Add(low, high);
            low = Point.Add(low, low);
        }

        Point.Swap(ref low, ref high, 0 - swapped);
        if (low.Z.IsZero)
        {
            return false;
        }

        P256Number scale = low.Z.Invert();
        (low.X * scale).Write(x);
        (low.Y * scale).Write(y);
        return true;
    }

    private static P256Number Read(string digits)
    {
        P256Number.TryRead(Convert.FromHexString(digits), out P256Number number);
        return number;
    }

    /// <summary>A point as three numbers, X / Z and Y / Z of which are where it is. Z is zero for the point that adds nothing.</summary>
    private struct Point(P256Number x, P256Number y, P256Number z)
    {
        public P256Number X = x;
        public P256Number Y = y;
        public P256Number Z = z;

        public static void Swap(ref Point a, ref Point b, ulong mask)
        {
            P256Number.Swap(ref a.X, ref b.X, mask);
            P256Number.Swap(ref a.Y, ref b.Y, mask);
            P256Number.Swap(ref a.Z, ref b.Z, mask);
        }

        public static Point Add(in Point a, in Point b)
        {
            P256Number xx = a.X * b.X;
            P256Number yy = a.Y * b.Y;
            P256Number zz = a.Z * b.Z;
            P256Number xy = ((a.X + a.Y) * (b.X + b.Y)) - (xx + yy);
            P256Number yz = ((a.Y + a.Z) * (b.Y + b.Z)) - (yy + zz);
            P256Number xz = ((a.X + a.Z) * (b.X + b.Z)) - (xx + zz);

            P256Number part = xz - (s_b * zz);
            part = part + part + part;
            P256Number minus = yy - part;
            P256Number plus = yy + part;

            P256Number zz3 = zz + zz + zz;
            P256Number side = (s_b * xz) - zz3 - xx;
            side = side + side + side;
            P256Number xx3 = xx + xx + xx - zz3;

            return new Point(
                (xy * plus) - (yz * side),
                (plus * minus) + (xx3 * side),
                (yz * minus) + (xy * xx3));
        }
    }
}
