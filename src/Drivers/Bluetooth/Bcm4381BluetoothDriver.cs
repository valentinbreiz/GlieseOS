using System;
using System.Diagnostics;
using Cosmos.Kernel.HAL.DriverKit;
using Cosmos.Kernel.HAL.DriverKit.Buses.Platform;
using GlieseOS.Drivers.Serial;

namespace GlieseOS.Drivers.Bluetooth;

/// <summary>
/// The driver of the Bluetooth half of the Pixel Watch 3's radio chip, over Cosmos's driver
/// kit: it turns the chip on, reads what it is and gives it its firmware
/// (<see cref="Bcm4381Bluetooth"/>). Nothing is sent on the air yet.
/// <see cref="Probe"/> and <see cref="OnDetach"/> run in thread context.
/// </summary>
[Driver]
internal sealed class Bcm4381BluetoothDriver : Driver
{
    /// <summary>The string the chip's node is named with. The watch's own device tree has no node for the chip, only for its pins.</summary>
    public const string Compatible = "brcm,bcm4381-bt";

    private const ulong MicrosecondsPerSecond = 1000000;

    private readonly DeviceMatch[] _matches = [PlatformMatch.Compatible(Compatible)];

    /// <inheritdoc/>
    public override string Name => nameof(Bcm4381BluetoothDriver);

    /// <inheritdoc/>
    public override ReadOnlySpan<DeviceMatch> Matches => _matches;

    /// <summary>Turns the chip on, reads what it is and gives it its firmware.</summary>
    /// <returns>Bound when the chip answers, whatever its firmware does; failed with what it did not answer.</returns>
    public override ProbeResult Probe(DeviceBinding binding)
    {
        KitHost host = new(binding, DriverTrace.Bluetooth);
        long start = Stopwatch.GetTimestamp();
        Bcm4381Bluetooth chip = new(
            binding.Node.Access<SerialAccess>(),
            host,
            host,
            () => (ulong)(Stopwatch.GetTimestamp() - start) * MicrosecondsPerSecond / (ulong)Stopwatch.Frequency);
        string? failure = chip.Start();
        if (failure is not null)
        {
            // Nothing will use it: the chip is not left on.
            chip.Line.Rest();
            chip.Power.Off();
            return ProbeResult.Failed(failure);
        }

        // The node is bound from here whatever the firmware does: what the chip said stays on
        // it for whoever looks.
        binding.DriverState = chip;
        byte[]? firmware = BluetoothFirmwareFile.Load();
        if (firmware is null)
        {
            host.Stage("bt: no firmware in this build");
            return ProbeResult.Bound;
        }

        failure = chip.Load(firmware);
        if (failure is not null)
        {
            host.Stage($"bt: {failure}");
        }

        return ProbeResult.Bound;
    }

    /// <summary>Turns the chip off.</summary>
    public override void OnDetach(DeviceBinding binding, DetachReason reason)
    {
        if (binding.DriverState is Bcm4381Bluetooth chip)
        {
            chip.Line.Rest();
            chip.Power.Off();
        }
    }
}
