using System;
using Cosmos.Kernel.HAL.DriverKit;

namespace GlieseOS.Drivers.I2c;

/// <summary>
/// The identity of a device on an I2C bus, for Cosmos's driver kit, which has no I2C bus of
/// its own: the bus it sits on, its address there and the strings drivers match on, named as
/// a device tree names them. Path is <c>i2c:bus-address</c>, the address in hexadecimal.
/// </summary>
internal sealed class I2cIdentity : DeviceIdentity
{
    private readonly string[] _compatible;

    /// <param name="bus">The bus's name, the address of its controller's node.</param>
    /// <param name="deviceAddress">The device's 7-bit address.</param>
    /// <param name="compatible">The strings drivers match on, at least one, most specific first.</param>
    /// <exception cref="ArgumentException"><paramref name="compatible"/> is empty.</exception>
    public I2cIdentity(string bus, byte deviceAddress, string[] compatible)
    {
        if (compatible.Length == 0)
        {
            throw new ArgumentException("An I2C identity carries at least one compatible string.", nameof(compatible));
        }

        DeviceAddress = deviceAddress;
        Address = $"{bus}-{deviceAddress:x2}";
        _compatible = compatible;
    }

    /// <inheritdoc/>
    public override string BusName => "i2c";

    /// <inheritdoc/>
    public override string Address { get; }

    /// <summary>The device's 7-bit address on its bus.</summary>
    public byte DeviceAddress { get; }

    /// <summary>True when <paramref name="value"/> is one of the compatible strings.</summary>
    public bool IsCompatible(string value)
    {
        for (int i = 0; i < _compatible.Length; i++)
        {
            if (string.Equals(_compatible[i], value, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <inheritdoc/>
    public override string Describe()
    {
        return $"compatible {string.Join(", ", _compatible)}";
    }
}
