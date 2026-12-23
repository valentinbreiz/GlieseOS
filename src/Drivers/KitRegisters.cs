using Cosmos.Kernel.HAL.DriverKit;
using Cosmos.Kernel.HAL.DriverKit.Resources;

namespace GlieseOS.Drivers;

/// <summary>A register window of Cosmos's driver kit, as the registers a driver's code reads and writes.</summary>
internal sealed class KitRegisters : IRegisters
{
    private readonly RegisterWindow _window;

    private KitRegisters(RegisterWindow window)
    {
        _window = window;
    }

    /// <summary>
    /// The registers of a node's resource: the model a bench gave, else the resource itself,
    /// mapped by the kit and released by it with the binding.
    /// </summary>
    /// <param name="binding">The node's binding. Thread context, as for <see cref="DeviceBinding.MapRegisters"/>.</param>
    /// <param name="resourceIndex">The resource's place among the node's.</param>
    /// <param name="bench">The bench's registers, null on the watch.</param>
    public static IRegisters Open(DeviceBinding binding, int resourceIndex, IRegisterProvider? bench)
    {
        return bench is not null ? bench.Open(resourceIndex) : new KitRegisters(binding.MapRegisters(resourceIndex));
    }

    /// <inheritdoc/>
    public uint Read32(uint offset)
    {
        return _window.Read32(offset);
    }

    /// <inheritdoc/>
    public void Write32(uint offset, uint value)
    {
        _window.Write32(offset, value);
    }
}
