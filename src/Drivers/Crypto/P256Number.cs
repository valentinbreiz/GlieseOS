using System;
using System.Buffers.Binary;

namespace GlieseOS.Drivers.Crypto;

/// <summary>
/// A number of the arithmetic the curve P-256 is drawn in: what is left of a division by the
/// prime p = 2^256 - 2^224 + 2^192 + 2^96 - 1. It is held times 2^256 (Montgomery's form), in
/// which a product needs no division. No operation takes another path for another value.
/// </summary>
internal readonly struct P256Number
{
    public const int ByteLength = 32;

    // The prime, its lowest 64 bits first.
    private const ulong Prime0 = 0xFFFFFFFFFFFFFFFF;
    private const ulong Prime1 = 0x00000000FFFFFFFF;
    private const ulong Prime2 = 0x0000000000000000;
    private const ulong Prime3 = 0xFFFFFFFF00000001;

    /// <summary>2^512 over p, what is left of it: a product with it puts a number in the form.</summary>
    private static readonly P256Number s_intoForm = new(0x0000000000000003, 0xFFFFFFFBFFFFFFFF, 0xFFFFFFFFFFFFFFFE, 0x00000004FFFFFFFD);

    private readonly ulong _0;
    private readonly ulong _1;
    private readonly ulong _2;
    private readonly ulong _3;

    private P256Number(ulong v0, ulong v1, ulong v2, ulong v3)
    {
        _0 = v0;
        _1 = v1;
        _2 = v2;
        _3 = v3;
    }

    /// <summary>One, in the form.</summary>
    public static P256Number One => new(0x0000000000000001, 0xFFFFFFFF00000000, 0xFFFFFFFFFFFFFFFF, 0x00000000FFFFFFFE);

    public bool IsZero => (_0 | _1 | _2 | _3) == 0;

    /// <summary>Reads a number of 32 bytes, the highest first.</summary>
    /// <returns>False for one that is not under p.</returns>
    public static bool TryRead(ReadOnlySpan<byte> bytes, out P256Number number)
    {
        P256Number plain = new(
            BinaryPrimitives.ReadUInt64BigEndian(bytes[24..]),
            BinaryPrimitives.ReadUInt64BigEndian(bytes[16..]),
            BinaryPrimitives.ReadUInt64BigEndian(bytes[8..]),
            BinaryPrimitives.ReadUInt64BigEndian(bytes));
        ulong borrow = 0;
        Subtract(plain._0, Prime0, ref borrow);
        Subtract(plain._1, Prime1, ref borrow);
        Subtract(plain._2, Prime2, ref borrow);
        Subtract(plain._3, Prime3, ref borrow);
        number = plain * s_intoForm;
        return borrow != 0;
    }

    /// <summary>Writes the number in 32 bytes, the highest first.</summary>
    public void Write(Span<byte> bytes)
    {
        P256Number plain = this * new P256Number(1, 0, 0, 0);
        BinaryPrimitives.WriteUInt64BigEndian(bytes, plain._3);
        BinaryPrimitives.WriteUInt64BigEndian(bytes[8..], plain._2);
        BinaryPrimitives.WriteUInt64BigEndian(bytes[16..], plain._1);
        BinaryPrimitives.WriteUInt64BigEndian(bytes[24..], plain._0);
    }

    public static P256Number operator +(in P256Number a, in P256Number b)
    {
        ulong carry = 0;
        ulong v0 = Add(a._0, b._0, ref carry);
        ulong v1 = Add(a._1, b._1, ref carry);
        ulong v2 = Add(a._2, b._2, ref carry);
        ulong v3 = Add(a._3, b._3, ref carry);
        return Reduce(v0, v1, v2, v3, carry);
    }

    public static P256Number operator -(in P256Number a, in P256Number b)
    {
        ulong borrow = 0;
        ulong v0 = Subtract(a._0, b._0, ref borrow);
        ulong v1 = Subtract(a._1, b._1, ref borrow);
        ulong v2 = Subtract(a._2, b._2, ref borrow);
        ulong v3 = Subtract(a._3, b._3, ref borrow);

        // Under zero: p is added back, or nothing.
        ulong mask = 0 - borrow;
        ulong carry = 0;
        v0 = Add(v0, Prime0 & mask, ref carry);
        v1 = Add(v1, Prime1 & mask, ref carry);
        v2 = Add(v2, Prime2 & mask, ref carry);
        v3 = Add(v3, Prime3 & mask, ref carry);
        return new P256Number(v0, v1, v2, v3);
    }

    public static P256Number operator *(in P256Number a, in P256Number b)
    {
        ulong t0 = 0;
        ulong t1 = 0;
        ulong t2 = 0;
        ulong t3 = 0;
        ulong t4 = 0;
        for (int i = 0; i < 4; i++)
        {
            ulong by = i switch { 0 => b._0, 1 => b._1, 2 => b._2, _ => b._3 };
            ulong high = 0;
            t0 = MultiplyAdd(a._0, by, t0, ref high);
            t1 = MultiplyAdd(a._1, by, t1, ref high);
            t2 = MultiplyAdd(a._2, by, t2, ref high);
            t3 = MultiplyAdd(a._3, by, t3, ref high);
            ulong t5 = 0;
            t4 = Add(t4, high, ref t5);

            // As many times p as makes the lowest 64 bits zero, which is those bits themselves:
            // p is one under a multiple of 2^64. They are then dropped.
            ulong times = t0;
            high = 0;
            MultiplyAdd(times, Prime0, t0, ref high);
            t0 = MultiplyAdd(times, Prime1, t1, ref high);
            t1 = MultiplyAdd(times, Prime2, t2, ref high);
            t2 = MultiplyAdd(times, Prime3, t3, ref high);
            ulong carry = 0;
            t3 = Add(t4, high, ref carry);
            t4 = t5 + carry;
        }

        return Reduce(t0, t1, t2, t3, t4);
    }

    /// <summary>The number that gives one with this one: this one to the power p - 2. Zero gives zero.</summary>
    public P256Number Invert()
    {
        P256Number result = One;
        for (int bit = 255; bit >= 0; bit--)
        {
            result *= result;
            ulong part = (bit / 64) switch { 0 => Prime0 - 2, 1 => Prime1, 2 => Prime2, _ => Prime3 };
            if (((part >> (bit % 64)) & 1) != 0)
            {
                result *= this;
            }
        }

        return result;
    }

    /// <summary>Exchanges two numbers, or leaves them, by the same path.</summary>
    /// <param name="mask">All ones to exchange them, zero to leave them.</param>
    public static void Swap(ref P256Number a, ref P256Number b, ulong mask)
    {
        ulong d0 = (a._0 ^ b._0) & mask;
        ulong d1 = (a._1 ^ b._1) & mask;
        ulong d2 = (a._2 ^ b._2) & mask;
        ulong d3 = (a._3 ^ b._3) & mask;
        a = new P256Number(a._0 ^ d0, a._1 ^ d1, a._2 ^ d2, a._3 ^ d3);
        b = new P256Number(b._0 ^ d0, b._1 ^ d1, b._2 ^ d2, b._3 ^ d3);
    }

    /// <summary>Takes p away once from a number under twice p, or nothing from one that is under it.</summary>
    /// <param name="over">The number's bits past the 256th.</param>
    private static P256Number Reduce(ulong v0, ulong v1, ulong v2, ulong v3, ulong over)
    {
        ulong borrow = 0;
        ulong r0 = Subtract(v0, Prime0, ref borrow);
        ulong r1 = Subtract(v1, Prime1, ref borrow);
        ulong r2 = Subtract(v2, Prime2, ref borrow);
        ulong r3 = Subtract(v3, Prime3, ref borrow);
        Subtract(over, 0, ref borrow);

        // It was under p already: what it was is kept.
        ulong keep = 0 - borrow;
        return new P256Number(
            (v0 & keep) | (r0 & ~keep),
            (v1 & keep) | (r1 & ~keep),
            (v2 & keep) | (r2 & ~keep),
            (v3 & keep) | (r3 & ~keep));
    }

    private static ulong Add(ulong a, ulong b, ref ulong carry)
    {
        ulong sum = a + b;
        ulong over = sum < a ? 1UL : 0;
        ulong result = sum + carry;
        carry = over + (result < sum ? 1UL : 0);
        return result;
    }

    private static ulong Subtract(ulong a, ulong b, ref ulong borrow)
    {
        ulong difference = a - b;
        ulong under = a < b ? 1UL : 0;
        ulong result = difference - borrow;
        borrow = under + (difference < borrow ? 1UL : 0);
        return result;
    }

    /// <summary>A product, with two numbers added to it, of which <paramref name="high"/> keeps the high half.</summary>
    private static ulong MultiplyAdd(ulong a, ulong b, ulong c, ref ulong high)
    {
        ulong top = Math.BigMul(a, b, out ulong low);
        low += c;
        top += low < c ? 1UL : 0;
        low += high;
        top += low < high ? 1UL : 0;
        high = top;
        return low;
    }
}
