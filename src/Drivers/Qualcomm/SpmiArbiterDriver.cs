using System;
using Cosmos.Kernel.HAL.DriverKit;
using Cosmos.Kernel.HAL.DriverKit.Buses.Platform;
using GlieseOS.Drivers.Spmi;

namespace GlieseOS.Drivers.Qualcomm;

/// <summary>
/// The driver of the SW5100's SPMI bus, over Cosmos's driver kit: it reads what the bus's
/// arbiter says of itself (<see cref="SpmiArbiter"/>) and publishes each device the machine
/// has on the bus as a child node, for the device's own driver to bind.
/// <para>
/// Its node has four memory windows, in this order: the arbiter's core, the channels that
/// observe, the configuration and the channels that write. Its access object is the machine's
/// <see cref="SpmiArbiterBoard"/>, which names the few peripherals that are written to.
/// <see cref="Probe"/> runs in thread context.
/// </para>
/// </summary>
[Driver]
internal sealed class SpmiArbiterDriver : Driver
{
    /// <summary>The string the watch's own device tree names such a bus with.</summary>
    public const string Compatible = "qcom,spmi-pmic-arb";

    private readonly DeviceMatch[] _matches = [PlatformMatch.Compatible(Compatible)];

    /// <inheritdoc/>
    public override string Name => nameof(SpmiArbiterDriver);

    /// <inheritdoc/>
    public override ReadOnlySpan<DeviceMatch> Matches => _matches;

    /// <summary>Reads the arbiter and publishes the bus's devices.</summary>
    /// <returns>Bound with the devices published; declined for a node with no board description; failed with what the arbiter said.</returns>
    public override ProbeResult Probe(DeviceBinding binding)
    {
        if (!binding.Node.TryGetAccess(out SpmiArbiterBoard? board))
        {
            return ProbeResult.Declined("no devices on the node");
        }

        KitHost host = new(binding, DriverTrace.Battery);
        SpmiArbiter arbiter = new(
            KitRegisters.Open(binding, SpmiArbiter.CoreResource, board.Bench),
            KitRegisters.Open(binding, SpmiArbiter.ChannelsResource, board.Bench),
            KitRegisters.Open(binding, SpmiArbiter.ConfigurationResource, board.Bench),
            board.Environment,
            host,
            host)
        {
            Writers = KitRegisters.Open(binding, SpmiArbiter.WritersResource, board.Bench),
            Writable = board.Writable,
        };

        string? failure = arbiter.Start();
        if (failure is not null)
        {
            return ProbeResult.Failed(failure);
        }

        binding.DriverState = arbiter;

        // The node's address is "name@hex": the bus is named by the hex part.
        string address = binding.Node.Identity.Address;
        string name = address.Substring(address.IndexOf('@') + 1);
        for (int i = 0; i < board.Devices.Length; i++)
        {
            SpmiDevice device = board.Devices[i];
            binding.PublishChild(new SpmiIdentity(name, device.Slave, device.Compatible), [], [], new SpmiAccess(arbiter, device.Slave));
        }

        return ProbeResult.Bound;
    }
}
