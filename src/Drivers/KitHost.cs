using Cosmos.Kernel.HAL.DriverKit;

namespace GlieseOS.Drivers;

/// <summary>
/// What the driver kit gives a driver's code besides registers: its busy wait and its log,
/// both through the device's binding. A stage goes to the kit's log, which is on the panel
/// while the drivers start, and to <see cref="DriverTrace"/>. Neither is called from an
/// interrupt handler.
/// </summary>
internal sealed class KitHost : IDelay, IDriverLog
{
    private readonly DeviceBinding _binding;

    public KitHost(DeviceBinding binding)
    {
        _binding = binding;
    }

    /// <inheritdoc/>
    public void Wait(uint microseconds)
    {
        _binding.Delay(microseconds);
    }

    /// <inheritdoc/>
    public void Stage(string text)
    {
        _binding.Log(text);
        DriverTrace.Add(text);
    }
}
