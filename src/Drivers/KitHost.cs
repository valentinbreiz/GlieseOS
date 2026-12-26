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
    private readonly string _topic;

    /// <param name="topic">What the driver's stages are about, one of <see cref="DriverTrace"/>'s.</param>
    public KitHost(DeviceBinding binding, string topic)
    {
        _binding = binding;
        _topic = topic;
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
        DriverTrace.Add(_topic, text);
    }
}
