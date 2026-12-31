using Cosmos.Kernel.HAL.DriverKit.Buses.Platform;
using Cosmos.Kernel.HAL.DriverKit.Resources;

namespace GlieseOS.Drivers.Machine;

/// <summary>
/// Devices of a machine that are to start after others, as the access object of a node that
/// stands for them. Cosmos offers nodes to drivers in the order they are published, and what a
/// driver publishes comes after every node that was there: these are published by the node's
/// driver (<see cref="SimpleBusDriver"/>), so they start once what was published before the
/// node has started, and what that published in its turn.
/// </summary>
internal sealed class SimpleBus
{
    /// <param name="devices">The devices, in the order they are to start.</param>
    public SimpleBus(params Device[] devices)
    {
        Devices = devices;
    }

    public Device[] Devices { get; }

    /// <summary>A device: what it is, its memory windows and its access object.</summary>
    public sealed record Device(PlatformIdentity Identity, DeviceResource[] Resources, object Access);
}
