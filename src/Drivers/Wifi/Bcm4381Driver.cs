using System;
using Cosmos.Kernel.HAL.DriverKit;
using GlieseOS.Drivers.Sdio;

namespace GlieseOS.Drivers.Wifi;

/// <summary>
/// The driver of the Pixel Watch 3's WiFi chip over Cosmos's driver kit, as far as it goes
/// yet: it reaches the chip behind its SDIO card (<see cref="Bcm4381"/>) and reads what it
/// is. The chip has no firmware in it after that, and joins no network.
/// <see cref="Probe"/> runs in thread context.
/// </summary>
[Driver]
internal sealed class Bcm4381Driver : Driver
{
    private readonly DeviceMatch[] _matches = [SdioMatch.Vendor(Bcm4381.Vendor)];

    /// <inheritdoc/>
    public override string Name => nameof(Bcm4381Driver);

    /// <inheritdoc/>
    public override ReadOnlySpan<DeviceMatch> Matches => _matches;

    /// <summary>Reaches the chip and reads what it is.</summary>
    /// <param name="binding">The card's node and the kit's facilities for it.</param>
    /// <returns>Bound when it is the watch's chip; failed with the step that did not pass.</returns>
    public override ProbeResult Probe(DeviceBinding binding)
    {
        KitHost host = new(binding, DriverTrace.Wifi);
        Bcm4381 chip = new(binding.Node.Access<SdioCard>(), host, host);
        string? failure = chip.Start();
        if (failure is not null)
        {
            return ProbeResult.Failed(failure);
        }

        binding.DriverState = chip;
        return ProbeResult.Bound;
    }
}
