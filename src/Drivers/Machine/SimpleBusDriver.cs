using System;
using Cosmos.Kernel.HAL.DriverKit;
using Cosmos.Kernel.HAL.DriverKit.Buses.Platform;

namespace GlieseOS.Drivers.Machine;

/// <summary>
/// The driver of a <see cref="SimpleBus"/>, over Cosmos's driver kit: it publishes the devices
/// the node stands for, and does nothing else. <see cref="Probe"/> runs in thread context.
/// </summary>
[Driver]
internal sealed class SimpleBusDriver : Driver
{
    /// <summary>The string a device tree names such a node with.</summary>
    public const string Compatible = "simple-bus";

    private readonly DeviceMatch[] _matches = [PlatformMatch.Compatible(Compatible)];

    /// <inheritdoc/>
    public override string Name => nameof(SimpleBusDriver);

    /// <inheritdoc/>
    public override ReadOnlySpan<DeviceMatch> Matches => _matches;

    /// <summary>Publishes the devices.</summary>
    /// <returns>Bound; declined for a node that names none.</returns>
    public override ProbeResult Probe(DeviceBinding binding)
    {
        if (!binding.Node.TryGetAccess(out SimpleBus? bus))
        {
            return ProbeResult.Declined("no devices on the node");
        }

        for (int i = 0; i < bus.Devices.Length; i++)
        {
            SimpleBus.Device device = bus.Devices[i];
            binding.PublishChild(device.Identity, device.Resources, [], device.Access);
        }

        return ProbeResult.Bound;
    }
}
