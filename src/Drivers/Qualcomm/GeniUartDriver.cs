using System;
using System.Diagnostics;
using Cosmos.Kernel.HAL.DriverKit;
using Cosmos.Kernel.HAL.DriverKit.Buses.Platform;
using GlieseOS.Drivers.Serial;

namespace GlieseOS.Drivers.Qualcomm;

/// <summary>
/// The driver of a serial line on a serial engine of the SW5100, over Cosmos's driver kit: it
/// starts the line's engine (<see cref="Sw5100Uart"/>) and publishes the device at the line's
/// other end as a child node, for the device's own driver to bind.
/// <para>
/// Its node has the three memory windows of an I2C bus's, in the same order
/// (<see cref="GeniI2cDriver"/>). Its access object is the machine's <see cref="GeniUartBoard"/>.
/// <see cref="Probe"/> runs in thread context.
/// </para>
/// </summary>
[Driver]
internal sealed class GeniUartDriver : Driver
{
    /// <summary>The string the watch's own device tree names such a line with.</summary>
    public const string Compatible = "qcom,msm-geni-serial-hs";

    private const ulong MicrosecondsPerSecond = 1000000;

    private readonly DeviceMatch[] _matches = [PlatformMatch.Compatible(Compatible)];

    /// <inheritdoc/>
    public override string Name => nameof(GeniUartDriver);

    /// <inheritdoc/>
    public override ReadOnlySpan<DeviceMatch> Matches => _matches;

    /// <summary>Starts the line's engine and publishes the device at its other end.</summary>
    /// <param name="binding">The line's node and the kit's facilities for it.</param>
    /// <returns>Bound with the device published; declined for a node with no board description; failed with the step that did not pass.</returns>
    public override ProbeResult Probe(DeviceBinding binding)
    {
        if (!binding.Node.TryGetAccess(out GeniUartBoard? board))
        {
            return ProbeResult.Declined("no pins and device on the node");
        }

        KitHost host = new(binding, board.Topic);
        IRegisters pins = KitRegisters.Open(binding, GeniI2cDriver.PinsResource, board.Bench);
        long start = Stopwatch.GetTimestamp();
        Sw5100Uart line = new(
            KitRegisters.Open(binding, GeniI2cDriver.EngineResource, board.Bench),
            KitRegisters.Open(binding, GeniI2cDriver.ClocksResource, board.Bench),
            pins,
            board,
            host,
            host,
            () => (ulong)(Stopwatch.GetTimestamp() - start) * MicrosecondsPerSecond / (ulong)Stopwatch.Frequency);
        string? failure = line.Start();
        if (failure is not null)
        {
            return ProbeResult.Failed(failure);
        }

        binding.DriverState = line;

        // The node's address is "name@hex": the device is named by the hex part.
        string address = binding.Node.Identity.Address;
        string name = $"{board.Device.Name}@{address.Substring(address.IndexOf('@') + 1)}";
        binding.PublishChild(new PlatformIdentity(name, board.Device.Compatible), [], [], new SerialAccess(line, new Sw5100DevicePower(pins, board.Device)));
        return ProbeResult.Bound;
    }
}
