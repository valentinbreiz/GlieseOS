using System;

namespace GlieseOS.Drivers.I2c;

/// <summary>An I2C bus, seen from what masters it: one transfer at a time, from thread context.</summary>
internal interface II2cController
{
    /// <summary>
    /// Writes <paramref name="written"/> to the device at <paramref name="address"/>, then
    /// reads <paramref name="read"/> from it after a repeated start, the bus being kept
    /// between the two. Either part may be empty; the bus is released at the end.
    /// </summary>
    /// <param name="address">The device's 7-bit address.</param>
    /// <param name="written">The bytes to write first.</param>
    /// <param name="read">Where the bytes read land; filled only when the result is <see cref="I2cStatus.Done"/>.</param>
    I2cStatus Transfer(byte address, ReadOnlySpan<byte> written, Span<byte> read);
}
