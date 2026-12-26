using Cosmos.Kernel.HAL.DriverKit;

namespace GlieseOS.Drivers.Spmi;

/// <summary>A match over SPMI identities: one compatible string.</summary>
internal sealed class SpmiMatch : DeviceMatch
{
    private readonly string _compatible;

    private SpmiMatch(string compatible)
    {
        _compatible = compatible;
    }

    /// <inheritdoc/>
    public override int Specificity => 1;

    /// <summary>Matches every SPMI device one of whose compatible strings is <paramref name="value"/>.</summary>
    public static SpmiMatch Compatible(string value)
    {
        return new SpmiMatch(value);
    }

    /// <inheritdoc/>
    public override bool Matches(DeviceIdentity identity)
    {
        return identity is SpmiIdentity device && device.IsCompatible(_compatible);
    }
}
