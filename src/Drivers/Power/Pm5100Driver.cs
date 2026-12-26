using System;
using Cosmos.Kernel.HAL.DriverKit;
using GlieseOS.Drivers.Spmi;

namespace GlieseOS.Drivers.Power;

/// <summary>
/// The driver of the watch's power chip, over Cosmos's driver kit: it checks what the chip is
/// and leaves it on its node (<see cref="Pm5100"/>), for whoever wants the battery to read.
/// <see cref="Probe"/> runs in thread context.
/// </summary>
[Driver]
internal sealed class Pm5100Driver : Driver
{
    /// <summary>The string that names the chip. The watch's own device tree says "qcom,spmi-pmic", which any of its maker's chips would match.</summary>
    public const string Compatible = "qcom,pm5100";

    private readonly DeviceMatch[] _matches = [SpmiMatch.Compatible(Compatible)];

    /// <inheritdoc/>
    public override string Name => nameof(Pm5100Driver);

    /// <inheritdoc/>
    public override ReadOnlySpan<DeviceMatch> Matches => _matches;

    /// <summary>Asks the chip what it is and reads the battery once.</summary>
    /// <returns>Bound when it is a power chip; declined for a node with no bus; failed with what it said.</returns>
    public override ProbeResult Probe(DeviceBinding binding)
    {
        if (!binding.Node.TryGetAccess(out SpmiAccess? access))
        {
            return ProbeResult.Declined("no bus on the node");
        }

        Pm5100 chip = new(access, new KitHost(binding, DriverTrace.Battery));
        string? failure = chip.Start();
        if (failure is not null)
        {
            return ProbeResult.Failed(failure);
        }

        binding.DriverState = chip;
        Pm5100.Use(chip);
        return ProbeResult.Bound;
    }

    /// <summary>Takes the chip away from the kernel. It is left as it is.</summary>
    public override void OnDetach(DeviceBinding binding, DetachReason reason)
    {
        if (ReferenceEquals(Pm5100.Current, binding.DriverState))
        {
            Pm5100.Use(null);
        }
    }
}
