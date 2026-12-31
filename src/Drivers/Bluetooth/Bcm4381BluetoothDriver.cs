using System;
using System.Diagnostics;
using System.Security.Cryptography;
using Cosmos.Kernel.HAL.DriverKit;
using Cosmos.Kernel.HAL.DriverKit.Buses.Platform;
using Cosmos.Kernel.HAL.DriverKit.Threading;
using GlieseOS.Drivers.Bluetooth.Link;
using GlieseOS.Drivers.Serial;
using GlieseOS.Notifications;

namespace GlieseOS.Drivers.Bluetooth;

/// <summary>
/// The driver of the Bluetooth half of the Pixel Watch 3's radio chip, over Cosmos's driver
/// kit: it turns the chip on, reads what it is and gives it its firmware
/// (<see cref="Bcm4381Bluetooth"/>), then has the watch found by phones
/// (<see cref="PhoneLink"/>). The kit's worker serves the link, a hundred times a second: the
/// chip waits when it is not read, so nothing is lost in between.
/// <see cref="Probe"/> and <see cref="OnDetach"/> run in thread context.
/// </summary>
[Driver]
internal sealed class Bcm4381BluetoothDriver : Driver
{
    /// <summary>The string the chip's node is named with. The watch's own device tree has no node for the chip, only for its pins.</summary>
    public const string Compatible = "brcm,bcm4381-bt";

    /// <summary>
    /// What phones see. The app Gadgetbridge knows by its first word a watch that takes lines of
    /// text as a Bangle.js does.
    /// </summary>
    private const string WatchName = "Espruino Gliese";

    /// <summary>How often the chip is looked at.</summary>
    private const uint PeriodMilliseconds = 10;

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
        Func<ulong> now = () => Microseconds(Stopwatch.GetTimestamp() - start);
        Bcm4381Bluetooth chip = new(binding.Node.Access<SerialAccess>(), host, host, now);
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

        failure = chip.Load(firmware) ?? Publish(binding, chip, host, now);
        if (failure is not null)
        {
            host.Stage($"bt: {failure}");
        }

        return ProbeResult.Bound;
    }

    /// <summary>Puts the watch on the air, and has the kit's worker serve it.</summary>
    /// <returns>Null when phones can find it, else why they cannot.</returns>
    private static string? Publish(DeviceBinding binding, Bcm4381Bluetooth chip, KitHost host, Func<ulong> now)
    {
#if TOUCH_BENCH
        // The bench plays a link that was written down, whose numbers were its chip's alone.
        RandomFiller random = static bytes => bytes.Clear();
#else
        RandomFiller random = RandomNumberGenerator.Fill;
#endif
        PhoneLink link = new(chip.Port, chip.Address, WatchName, random, host, now);
        PhoneNotifications.Use(link);
        if (link.Start() is null && !binding.TrySchedulePeriodic(PeriodMilliseconds, binding.CreateWorkItem(() => Serve(link, host))))
        {
            link.Stop("this kernel has no worker to serve the link");
        }

        // One that failed is the kernel's too: it says why.
        PhoneLink.Use(link);
        return link.Failure;
    }

    /// <summary>One look at the chip. The worker's.</summary>
    private static void Serve(PhoneLink link, KitHost host)
    {
        if (link.Failure is not null)
        {
            return;
        }

        try
        {
            if (link.Step() is string failure)
            {
                host.Stage($"bt: off, {failure}");
            }
        }
        catch (Exception exception)
        {
            // The kit never runs again a work item that threw: the link says why instead.
            link.Stop(exception.Message);
            host.Stage($"bt: off, {exception.Message}");
        }
    }

    /// <summary>A length of the processor's time, in two parts: a product of the whole would not hold after a few days.</summary>
    private static ulong Microseconds(long ticks)
    {
        ulong frequency = (ulong)Stopwatch.Frequency;
        ulong whole = (ulong)ticks / frequency;
        return (whole * MicrosecondsPerSecond) + (((ulong)ticks - (whole * frequency)) * MicrosecondsPerSecond / frequency);
    }

    /// <summary>Turns the chip off.</summary>
    public override void OnDetach(DeviceBinding binding, DetachReason reason)
    {
        PhoneLink.Use(null);
        if (binding.DriverState is Bcm4381Bluetooth chip)
        {
            chip.Line.Rest();
            chip.Power.Off();
        }
    }
}
