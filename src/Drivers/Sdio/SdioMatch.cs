using Cosmos.Kernel.HAL.DriverKit;

namespace GlieseOS.Drivers.Sdio;

/// <summary>A match over SDIO identities: every card of one maker.</summary>
internal sealed class SdioMatch : DeviceMatch
{
    private readonly ushort _vendor;

    private SdioMatch(ushort vendor)
    {
        _vendor = vendor;
    }

    /// <inheritdoc/>
    public override int Specificity => 1;

    /// <summary>Matches every card <paramref name="vendor"/> made.</summary>
    public static SdioMatch Vendor(ushort vendor)
    {
        return new SdioMatch(vendor);
    }

    /// <inheritdoc/>
    public override bool Matches(DeviceIdentity identity)
    {
        return identity is SdioIdentity card && card.Vendor == _vendor;
    }
}
