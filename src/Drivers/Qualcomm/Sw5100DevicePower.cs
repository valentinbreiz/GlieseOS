using GlieseOS.Drivers.Serial;

namespace GlieseOS.Drivers.Qualcomm;

/// <summary>The pins of the SW5100 that a device at the end of a serial line is turned on and kept awake with.</summary>
internal sealed class Sw5100DevicePower : ISerialDevicePower
{
    private readonly Sw5100Pins _pins;
    private readonly SerialDevice _device;

    /// <param name="pins">The pin controller's registers.</param>
    /// <param name="device">The device, with its pins.</param>
    public Sw5100DevicePower(IRegisters pins, SerialDevice device)
    {
        _pins = new Sw5100Pins(pins);
        _device = device;
    }

    /// <inheritdoc/>
    public string Condition => $"{Pin(_device.PowerPin)}, {Pin(_device.WakePin)}, {Pin(_device.HostWakePin)}";

    /// <inheritdoc/>
    public void Off()
    {
        _pins.DriveOutput(_device.WakePin, false);
        _pins.DriveOutput(_device.PowerPin, false);
        _pins.UseFunction(_device.HostWakePin, 0, PinPull.None);
    }

    /// <inheritdoc/>
    public void On()
    {
        _pins.SetLevel(_device.PowerPin, true);
        _pins.SetLevel(_device.WakePin, true);
    }

    /// <summary>A pin's number, its setting and what it reads.</summary>
    private string Pin(uint pin)
    {
        return $"{pin} {_pins.Control(pin):X} {(_pins.IsHigh(pin) ? 1 : 0)}";
    }
}
