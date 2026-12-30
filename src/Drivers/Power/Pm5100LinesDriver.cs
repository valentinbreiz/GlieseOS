using System;
using Cosmos.Kernel.HAL.DriverKit;
using GlieseOS.Drivers.Spmi;

namespace GlieseOS.Drivers.Power;

/// <summary>
/// The driver of the half of the watch's power chip that has its low-dropout lines, over
/// Cosmos's driver kit: it leaves them for whoever turns one on to look at
/// (<see cref="Pm5100Lines"/>). <see cref="Probe"/> runs in thread context.
/// </summary>
[Driver]
internal sealed class Pm5100LinesDriver : Driver
{
    /// <summary>The string that names that half of the chip.</summary>
    public const string Compatible = "qcom,pm5100-lines";

    private readonly DeviceMatch[] _matches = [SpmiMatch.Compatible(Compatible)];

    /// <inheritdoc/>
    public override string Name => nameof(Pm5100LinesDriver);

    /// <inheritdoc/>
    public override ReadOnlySpan<DeviceMatch> Matches => _matches;

    /// <summary>Says how the line whose voltage is known reads, and gives the lines to the kernel.</summary>
    /// <returns>Bound; declined for a node with no bus.</returns>
    public override ProbeResult Probe(DeviceBinding binding)
    {
        if (!binding.Node.TryGetAccess(out SpmiAccess? access))
        {
            return ProbeResult.Declined("no bus on the node");
        }

        Pm5100Lines lines = new(access);
        new KitHost(binding, DriverTrace.Supplies).Stage($"supply: known, {lines.Describe(Pm5100Lines.KnownLine)}");
        binding.DriverState = lines;
        Pm5100Lines.Use(lines);
        return ProbeResult.Bound;
    }

    /// <summary>Takes the lines away from the kernel. They are left as they are.</summary>
    public override void OnDetach(DeviceBinding binding, DetachReason reason)
    {
        if (ReferenceEquals(Pm5100Lines.Current, binding.DriverState))
        {
            Pm5100Lines.Use(null);
        }
    }
}
