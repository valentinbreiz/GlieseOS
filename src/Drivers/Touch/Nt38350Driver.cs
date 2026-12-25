using System;
using Cosmos.Kernel.HAL.DriverKit;
using Cosmos.Kernel.HAL.DriverKit.Threading;
using Cosmos.Kernel.System.Input;
using GlieseOS.Drivers.I2c;

namespace GlieseOS.Drivers.Touch;

/// <summary>
/// The driver of the Pixel Watch 3's touch controller over Cosmos's driver kit: it finds the
/// controller on its I2C bus (<see cref="Nt38350"/>) and publishes it as a pointer
/// (<see cref="TouchScreen"/>), which Cosmos's mouse manager takes like a mouse.
/// <see cref="Probe"/> and <see cref="OnDetach"/> run in thread context.
/// </summary>
[Driver]
internal sealed class Nt38350Driver : Driver
{
    /// <summary>The string the watch's own device tree names the controller with.</summary>
    public const string Compatible = "novatek,NVT-ts";

    /// <summary>How often the kit is asked to have a report read, when it can.</summary>
    private const uint PollPeriodMilliseconds = 10;

    private readonly DeviceMatch[] _matches = [I2cMatch.Compatible(Compatible)];

    /// <inheritdoc/>
    public override string Name => nameof(Nt38350Driver);

    /// <inheritdoc/>
    public override ReadOnlySpan<DeviceMatch> Matches => _matches;

    /// <summary>Finds the controller and publishes the touchscreen.</summary>
    /// <param name="binding">The controller's node and the kit's facilities for it.</param>
    /// <returns>Bound with the pointer published; declined in a kernel built without a pointer; failed when the controller did not answer.</returns>
    public override ProbeResult Probe(DeviceBinding binding)
    {
        if (!MouseManager.IsEnabled)
        {
            return ProbeResult.Declined("pointer support is compiled out");
        }

        KitHost host = new(binding, DriverTrace.Touch);
        Nt38350 chip = new(binding.Node.Access<I2cAccess>(), host, host);
        string? failure = chip.Start();
        if (failure is not null)
        {
            return ProbeResult.Failed(failure);
        }

        TouchScreen screen = new(chip);
        binding.DriverState = screen;

        // The kit reads the reports from its worker when the kernel has one. A kernel that
        // gets no timer interrupt has none, and reads them from its own loop.
        WorkItem poll = binding.CreateWorkItem(screen.PollIfDue);
        screen.PolledByKernel = !binding.TrySchedulePeriodic(PollPeriodMilliseconds, poll);
        screen.Sink = binding.PublishPointer(screen);
        TouchScreen.Use(screen);

        string restarted = chip.WasRestarted ? " restarted" : string.Empty;
        string pace = screen.PolledByKernel ? "read by the loop" : "read by the kit";
        host.Stage($"touch: fw {chip.FirmwareVersion}{restarted} {chip.MaxX}x{chip.MaxY} {pace}");
        return ProbeResult.Bound;
    }

    /// <summary>Takes the touchscreen away from the kernel. The controller is left as it is.</summary>
    public override void OnDetach(DeviceBinding binding, DetachReason reason)
    {
        if (ReferenceEquals(TouchScreen.Current, binding.DriverState))
        {
            TouchScreen.Use(null);
        }
    }
}
