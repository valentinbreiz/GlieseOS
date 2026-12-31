namespace GlieseOS.Drivers.Serial;

/// <summary>The pins a device at the end of a serial line is turned on and kept awake with.</summary>
internal interface ISerialDevicePower
{
    /// <summary>What the pins are set to and read, for a log.</summary>
    string Condition { get; }

    /// <summary>Turns the device off, and lets it sleep.</summary>
    void Off();

    /// <summary>Turns the device on, and keeps it awake.</summary>
    void On();
}
