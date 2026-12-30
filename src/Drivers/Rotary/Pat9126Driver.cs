using System;
using Cosmos.Kernel.HAL.DriverKit;
using Cosmos.Kernel.HAL.DriverKit.Threading;
using GlieseOS.Drivers.I2c;

namespace GlieseOS.Drivers.Rotary;

/// <summary>
/// The driver of the sensor that watches the Pixel Watch 3's crown turn, over Cosmos's driver
/// kit: it finds the sensor on its I2C bus (<see cref="Pat9126"/>) and has it read
/// (<see cref="RotarySensor"/>). It publishes no pointer: Cosmos takes the buttons of whichever
/// pointer reported last, so a crown that turned would lift the finger off the panel.
/// <see cref="Probe"/> and <see cref="OnDetach"/> run in thread context.
/// </summary>
[Driver]
internal sealed class Pat9126Driver : Driver
{
    /// <summary>The string the watch's own device tree names the sensor with.</summary>
    public const string Compatible = "pixart,pat9126";

    /// <summary>How often the kit is asked to have the sensor read, when it can.</summary>
    private const uint PollPeriodMilliseconds = 10;

    private readonly DeviceMatch[] _matches = [I2cMatch.Compatible(Compatible)];

    /// <inheritdoc/>
    public override string Name => nameof(Pat9126Driver);

    /// <inheritdoc/>
    public override ReadOnlySpan<DeviceMatch> Matches => _matches;

    /// <summary>Finds the sensor and has it read from then on.</summary>
    /// <returns>Bound with the crown read; failed when the sensor did not answer.</returns>
    public override ProbeResult Probe(DeviceBinding binding)
    {
        KitHost host = new(binding, DriverTrace.Crown);
        Pat9126 chip = new(binding.Node.Access<I2cAccess>(), host, host);
        string? failure = chip.Start();
        if (failure is not null)
        {
            return ProbeResult.Failed(failure);
        }

        RotarySensor sensor = new(chip);
        binding.DriverState = sensor;

        // As the touchscreen: by the kit's worker when the kernel has one, else by the kernel's
        // loop. So the two never use their bus at the same time.
        WorkItem poll = binding.CreateWorkItem(sensor.PollIfDue);
        sensor.PolledByKernel = !binding.TrySchedulePeriodic(PollPeriodMilliseconds, poll);
        RotarySensor.Use(sensor);
        chip.ReadLight(out byte light);
        host.Stage($"crown: light {light}, read by the {(sensor.PolledByKernel ? "loop" : "kit")}");
        return ProbeResult.Bound;
    }

    /// <summary>Takes the sensor away from the kernel. It is left as it is.</summary>
    public override void OnDetach(DeviceBinding binding, DetachReason reason)
    {
        if (ReferenceEquals(RotarySensor.Current, binding.DriverState))
        {
            RotarySensor.Use(null);
        }
    }
}
