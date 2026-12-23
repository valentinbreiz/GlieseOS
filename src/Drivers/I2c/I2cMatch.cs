using Cosmos.Kernel.HAL.DriverKit;

namespace GlieseOS.Drivers.I2c;

/// <summary>A match over I2C identities: one compatible string.</summary>
internal sealed class I2cMatch : DeviceMatch
{
    private readonly string _compatible;

    private I2cMatch(string compatible)
    {
        _compatible = compatible;
    }

    /// <inheritdoc/>
    public override int Specificity => 1;

    /// <summary>Matches every I2C device one of whose compatible strings is <paramref name="value"/>.</summary>
    public static I2cMatch Compatible(string value)
    {
        return new I2cMatch(value);
    }

    /// <inheritdoc/>
    public override bool Matches(DeviceIdentity identity)
    {
        return identity is I2cIdentity device && device.IsCompatible(_compatible);
    }
}
