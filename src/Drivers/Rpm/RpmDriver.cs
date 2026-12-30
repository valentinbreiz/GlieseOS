using System;
using Cosmos.Kernel.HAL.DriverKit;
using Cosmos.Kernel.HAL.DriverKit.Buses.Platform;

namespace GlieseOS.Drivers.Rpm;

/// <summary>
/// The driver of the SW5100's RPM, over Cosmos's driver kit: it opens the RPM's channel for
/// requests (<see cref="RpmLink"/>) and publishes each voltage the machine wants on as a child
/// node, for <see cref="RpmSupplyDriver"/> to turn on.
/// <para>
/// Its node has two memory windows, in this order: the memory shared with the RPM and the
/// doorbell. Its access object is the machine's <see cref="RpmBoard"/>. <see cref="Probe"/>
/// runs in thread context.
/// </para>
/// </summary>
[Driver]
internal sealed class RpmDriver : Driver
{
    /// <summary>The string the watch's own device tree names the link with.</summary>
    public const string Compatible = "qcom,glink-rpm";

    private readonly DeviceMatch[] _matches = [PlatformMatch.Compatible(Compatible)];

    /// <inheritdoc/>
    public override string Name => nameof(RpmDriver);

    /// <inheritdoc/>
    public override ReadOnlySpan<DeviceMatch> Matches => _matches;

    /// <summary>Opens the channel and publishes the voltages.</summary>
    /// <returns>Bound with the voltages published; declined for a node with no board description; failed with what the RPM said or did not.</returns>
    public override ProbeResult Probe(DeviceBinding binding)
    {
        if (!binding.Node.TryGetAccess(out RpmBoard? board))
        {
            return ProbeResult.Declined("no voltages on the node");
        }

        KitHost host = new(binding, DriverTrace.Supplies);
        RpmLink link = new(
            KitRegisters.Open(binding, RpmLink.MemoryResource, board.Bench),
            KitRegisters.Open(binding, RpmLink.DoorbellResource, board.Bench),
            host,
            host);

        string? failure = link.Start();
        if (failure is not null)
        {
            return ProbeResult.Failed(failure);
        }

        binding.DriverState = link;
        for (int i = 0; i < board.Supplies.Length; i++)
        {
            RpmSupply supply = board.Supplies[i];
            binding.PublishChild(new PlatformIdentity($"regulator@{supply.Line:x}", [RpmSupplyDriver.Compatible]), [], [], new RpmSupplyAccess(link, supply));
        }

        return ProbeResult.Bound;
    }
}
