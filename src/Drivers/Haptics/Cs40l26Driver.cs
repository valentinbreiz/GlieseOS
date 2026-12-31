using System;
using Cosmos.Kernel.HAL.DriverKit;
using GlieseOS.Drivers.I2c;
using GlieseOS.Drivers.Power;

namespace GlieseOS.Drivers.Haptics;

/// <summary>
/// The driver of the chip of the Pixel Watch 3's vibrator, over Cosmos's driver kit: it starts the
/// chip (<see cref="Cs40l26"/>) and gives the vibrator to the kernel (<see cref="VibratorMotor"/>).
/// <see cref="Probe"/> and <see cref="OnDetach"/> run in thread context.
/// </summary>
[Driver]
internal sealed class Cs40l26Driver : Driver
{
    /// <summary>The string the watch's own device tree names the chip with.</summary>
    public const string Compatible = "cirrus,cs40l26a";

    private readonly DeviceMatch[] _matches = [I2cMatch.Compatible(Compatible)];

    /// <inheritdoc/>
    public override string Name => nameof(Cs40l26Driver);

    /// <inheritdoc/>
    public override ReadOnlySpan<DeviceMatch> Matches => _matches;

    /// <summary>Starts the chip. Nothing vibrates yet.</summary>
    /// <returns>Bound with the vibrator the kernel's; failed with what the chip did not do.</returns>
    public override ProbeResult Probe(DeviceBinding binding)
    {
        KitHost host = new(binding, DriverTrace.Vibrator);
        Cs40l26 chip = new(binding.Node.Access<I2cAccess>(), Pm5100Pin.VibratorReset, host, host);
        string? failure = chip.Start();
        if (failure is not null)
        {
            return ProbeResult.Failed(failure);
        }

        VibratorMotor motor = new(chip);
        binding.DriverState = motor;
        VibratorMotor.Use(motor);
        return ProbeResult.Bound;
    }

    /// <summary>Takes the vibrator away from the kernel, its chip free to sleep.</summary>
    public override void OnDetach(DeviceBinding binding, DetachReason reason)
    {
        if (binding.DriverState is VibratorMotor motor && ReferenceEquals(VibratorMotor.Current, motor))
        {
            VibratorMotor.Use(null);
            motor.Chip.Rest();
        }
    }
}
