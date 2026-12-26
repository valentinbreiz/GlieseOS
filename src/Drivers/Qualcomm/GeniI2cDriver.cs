using System;
using Cosmos.Kernel.HAL.DriverKit;
using Cosmos.Kernel.HAL.DriverKit.Buses.Platform;
using GlieseOS.Drivers.I2c;

namespace GlieseOS.Drivers.Qualcomm;

/// <summary>
/// The driver of an I2C bus on a serial engine of the SW5100, over Cosmos's driver kit: it
/// brings the bus up (<see cref="Sw5100I2cBus"/>) and publishes each device the machine has
/// on it as a child node, for the device's own driver to bind.
/// <para>
/// Its node has three memory windows, in this order: the serial engine, the clock controller
/// and the pin controller. Its access object is the machine's <see cref="GeniI2cBoard"/>.
/// <see cref="Probe"/> runs in thread context on the kit's worker, or on the thread that
/// starts the drivers when the kernel has none.
/// </para>
/// </summary>
[Driver]
internal sealed class GeniI2cDriver : Driver
{
    /// <summary>The string the watch's own device tree names such a bus with.</summary>
    public const string Compatible = "qcom,i2c-geni";

    /// <summary>The places of the node's memory windows.</summary>
    public const int EngineResource = 0;
    public const int ClocksResource = 1;
    public const int PinsResource = 2;

    private readonly DeviceMatch[] _matches = [PlatformMatch.Compatible(Compatible)];

    /// <inheritdoc/>
    public override string Name => nameof(GeniI2cDriver);

    /// <inheritdoc/>
    public override ReadOnlySpan<DeviceMatch> Matches => _matches;

    /// <summary>Brings the bus up and publishes its devices.</summary>
    /// <param name="binding">The bus's node and the kit's facilities for it.</param>
    /// <returns>Bound with the devices published; declined for a node with no board description; failed with the step that did not pass.</returns>
    public override ProbeResult Probe(DeviceBinding binding)
    {
        if (!binding.Node.TryGetAccess(out GeniI2cBoard? board))
        {
            return ProbeResult.Declined("no pins and devices on the node");
        }

        // The node's windows are only mapped here: nothing is read before the bus's own
        // start, which sets the clocks first.
        KitHost host = new(binding, DriverTrace.Touch);
        Sw5100I2cBus bus = new(
            KitRegisters.Open(binding, EngineResource, board.Bench),
            KitRegisters.Open(binding, ClocksResource, board.Bench),
            KitRegisters.Open(binding, PinsResource, board.Bench),
            board,
            host,
            host);
        string? failure = bus.Start();
        if (failure is not null)
        {
            return ProbeResult.Failed(failure);
        }

        GeniI2cMaster master = bus.Master;
        binding.DriverState = master;

        // The node's address is "name@hex": the bus is named by the hex part.
        string address = binding.Node.Identity.Address;
        string name = address.Substring(address.IndexOf('@') + 1);
        for (int i = 0; i < board.Devices.Length; i++)
        {
            I2cDevice device = board.Devices[i];
            binding.PublishChild(new I2cIdentity(name, device.Address, device.Compatible), [], [], new I2cAccess(master, device.Address));
        }

        return ProbeResult.Bound;
    }
}
