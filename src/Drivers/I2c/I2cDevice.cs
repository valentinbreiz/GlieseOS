namespace GlieseOS.Drivers.I2c;

/// <summary>
/// A device a machine has on one of its I2C buses, as its description names it: nothing on an
/// I2C bus says what it is, so the bus's driver publishes what it is told.
/// </summary>
internal sealed class I2cDevice
{
    /// <param name="address">The device's 7-bit address.</param>
    /// <param name="compatible">The strings drivers match on, most specific first.</param>
    public I2cDevice(byte address, string[] compatible)
    {
        Address = address;
        Compatible = compatible;
    }

    public byte Address { get; }

    public string[] Compatible { get; }
}
