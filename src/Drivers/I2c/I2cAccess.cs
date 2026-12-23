using System;

namespace GlieseOS.Drivers.I2c;

/// <summary>
/// How the driver of an I2C device reaches it: the access object of its node. A device may
/// answer at more than one address (the watch's touch controller has two), so a transfer
/// names the address, and <see cref="Address"/> is the one the node is published at.
/// </summary>
internal sealed class I2cAccess : II2cController
{
    private readonly II2cController _bus;

    /// <param name="bus">The bus the device is on.</param>
    /// <param name="address">The device's 7-bit address.</param>
    public I2cAccess(II2cController bus, byte address)
    {
        _bus = bus;
        Address = address;
    }

    /// <summary>The address the device's node is published at.</summary>
    public byte Address { get; }

    /// <inheritdoc/>
    public I2cStatus Transfer(byte address, ReadOnlySpan<byte> written, Span<byte> read)
    {
        return _bus.Transfer(address, written, read);
    }
}
