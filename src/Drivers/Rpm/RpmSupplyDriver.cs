using System;
using Cosmos.Kernel.HAL.DriverKit;
using Cosmos.Kernel.HAL.DriverKit.Buses.Platform;
using GlieseOS.Drivers.Power;

namespace GlieseOS.Drivers.Rpm;

/// <summary>
/// The driver of one voltage the machine wants on, over Cosmos's driver kit: it has the RPM
/// turn it on, once, as it starts, and leaves it on. What the power chip itself says of the
/// line before and after goes to the log, so that a report tells whether it was off and
/// whether the RPM did it. <see cref="Probe"/> runs in thread context.
/// </summary>
[Driver]
internal sealed class RpmSupplyDriver : Driver
{
    /// <summary>The string the watch's own device tree names such a voltage with.</summary>
    public const string Compatible = "qcom,rpm-smd-regulator";

    /// <summary>What the watch's own system leaves the crown's sensor between its voltage and its first use.</summary>
    private const uint SettleMicroseconds = 20000;

    private readonly DeviceMatch[] _matches = [PlatformMatch.Compatible(Compatible)];

    /// <inheritdoc/>
    public override string Name => nameof(RpmSupplyDriver);

    /// <inheritdoc/>
    public override ReadOnlySpan<DeviceMatch> Matches => _matches;

    /// <summary>Turns the voltage on.</summary>
    /// <returns>Bound once the RPM said it is on; declined for a node with no voltage; failed with what the RPM said.</returns>
    public override ProbeResult Probe(DeviceBinding binding)
    {
        if (!binding.Node.TryGetAccess(out RpmSupplyAccess? access))
        {
            return ProbeResult.Declined("no voltage on the node");
        }

        KitHost host = new(binding, DriverTrace.Supplies);
        RpmSupply supply = access.Supply;
        Pm5100Lines? lines = Pm5100Lines.Current;
        host.Stage($"supply: before, {lines?.Describe(supply.Line) ?? "not looked at"}");
        host.Stage($"supply: line {supply.Line} on at {supply.Millivolts} mV, for {supply.User}");
        string? failure = access.Link.TurnOn(supply);
        if (failure is null)
        {
            binding.Delay(SettleMicroseconds);
        }

        host.Stage($"supply: {failure ?? "the RPM did it"}");
        host.Stage($"supply: after, {lines?.Describe(supply.Line) ?? "not looked at"}");
        return failure is null ? ProbeResult.Bound : ProbeResult.Failed(failure);
    }
}
