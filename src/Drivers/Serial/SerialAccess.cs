namespace GlieseOS.Drivers.Serial;

/// <summary>How the driver of a device at the end of a serial line reaches it: the access object of its node.</summary>
/// <param name="Line">The line the device is on.</param>
/// <param name="Power">The pins it is turned on with.</param>
internal sealed record SerialAccess(ISerialLine Line, ISerialDevicePower Power);
