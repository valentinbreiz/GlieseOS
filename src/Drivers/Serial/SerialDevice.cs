namespace GlieseOS.Drivers.Serial;

/// <summary>
/// The device at the other end of a serial line, as a machine describes it: the strings its
/// driver matches on, and the pins it is controlled with beside the line.
/// </summary>
/// <param name="Name">The name its node is published with, before the line's address.</param>
/// <param name="Compatible">The strings drivers match on, most specific first.</param>
/// <param name="PowerPin">The pin that turns the device on.</param>
/// <param name="WakePin">The pin that keeps it awake.</param>
/// <param name="HostWakePin">The pin it wakes the processor with.</param>
internal sealed record SerialDevice(string Name, string[] Compatible, uint PowerPin, uint WakePin, uint HostWakePin);
