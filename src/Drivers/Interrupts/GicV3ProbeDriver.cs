using System;
using Cosmos.Kernel.HAL.DriverKit;
using Cosmos.Kernel.HAL.DriverKit.Buses.Platform;

namespace GlieseOS.Drivers.Interrupts;

/// <summary>
/// Reads the machine's interrupt controller over Cosmos's driver kit, in a build made to find
/// out why the kernel gets no interrupt (<see cref="GicV3Probe"/>). It writes nothing: Cosmos
/// owns the controller, and what is read here is for the network diagnostics to say.
/// <para>
/// Its node has two memory windows: the distributor, then the processors' frames.
/// <see cref="Probe"/> runs in thread context.
/// </para>
/// </summary>
[Driver]
internal sealed class GicV3ProbeDriver : Driver
{
    /// <summary>The string a device tree names such a controller with.</summary>
    public const string Compatible = "arm,gic-v3";

    /// <summary>The places of the node's memory windows.</summary>
    public const int DistributorResource = 0;
    public const int ProcessorsResource = 1;

    private readonly DeviceMatch[] _matches = [PlatformMatch.Compatible(Compatible)];

    /// <inheritdoc/>
    public override string Name => nameof(GicV3ProbeDriver);

    /// <inheritdoc/>
    public override ReadOnlySpan<DeviceMatch> Matches => _matches;

    /// <summary>Reads the controller and keeps what it read as the node's state.</summary>
    /// <returns>Bound once it is read; failed when the distributor does not say it is a GICv3, with what it said.</returns>
    public override ProbeResult Probe(DeviceBinding binding)
    {
        KitHost host = new(binding, DriverTrace.Interrupts);
        GicV3Probe probe = new(
            KitRegisters.Open(binding, DistributorResource, bench: null),
            KitRegisters.Open(binding, ProcessorsResource, bench: null),
            binding.Node.Resources[ProcessorsResource].Length,
            host);
        string? stopped = probe.Read();
        if (stopped is not null)
        {
            return ProbeResult.Failed(stopped);
        }

        binding.DriverState = probe;
        return ProbeResult.Bound;
    }
}
