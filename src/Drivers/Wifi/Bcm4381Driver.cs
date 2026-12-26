using System;
using System.Diagnostics;
using Cosmos.Kernel.HAL.DriverKit;
using GlieseOS.Drivers.Sdio;

namespace GlieseOS.Drivers.Wifi;

/// <summary>
/// The driver of the Pixel Watch 3's WiFi chip over Cosmos's driver kit, as far as it goes
/// yet: it reaches the chip behind its SDIO card and reads what it is, gives it the
/// firmware the build holds, asks the firmware what it is and which address it has, has it
/// look once for the networks around, and joins the one the build names when it names one
/// (<see cref="Bcm4381"/>). Nothing is given an address on that network yet.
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

    /// <summary>Reaches the chip, reads what it is, starts its firmware, looks for networks and joins the build's.</summary>
    /// <param name="binding">The card's node and the kit's facilities for it.</param>
    /// <returns>Bound when it is the watch's chip, whatever its firmware does; failed with the step that did not pass.</returns>
    public override ProbeResult Probe(DeviceBinding binding)
    {
        KitHost host = new(binding, DriverTrace.Wifi);
        Bcm4381 chip = new(binding.Node.Access<SdioCard>(), host, host, Stopwatch.GetTimestamp);
        string? failure = chip.Start();
        if (failure is not null)
        {
            return ProbeResult.Failed(failure);
        }

        // The node is bound from here whatever the firmware does: what the chip read, and
        // why its firmware does not run, stay on the node for whoever looks. A node whose
        // driver failed keeps nothing.
        binding.DriverState = chip;
        WifiFirmware? firmware = WifiFirmwareFiles.Load();
        if (firmware is null)
        {
            host.Stage("bcm: no firmware in this build");
            return ProbeResult.Bound;
        }

        failure = chip.StartFirmware(firmware);
        if (failure is not null)
        {
            host.Stage($"bcm: {failure}");
            return ProbeResult.Bound;
        }

        failure = chip.LookForNetworks();
        if (failure is not null)
        {
            host.Stage($"wl: {failure}");
            return ProbeResult.Bound;
        }

        // A build that names no network joins none. One whose file does not read says what it lacks.
        WifiKnownNetwork? known = WifiNetworkFile.Load(out string why);
        if (known is null)
        {
            if (why.Length != 0)
            {
                host.Stage($"join: {why}");
            }

            return ProbeResult.Bound;
        }

        failure = chip.Join(known);
        if (failure is not null)
        {
            host.Stage($"join: {failure}");
        }

        return ProbeResult.Bound;
    }
}
