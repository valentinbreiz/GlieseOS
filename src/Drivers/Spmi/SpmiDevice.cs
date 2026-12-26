namespace GlieseOS.Drivers.Spmi;

/// <summary>A device a machine has on its SPMI bus, as its description names it.</summary>
internal sealed class SpmiDevice
{
    /// <param name="slave">The device's number on the bus, 0 to 15.</param>
    /// <param name="compatible">The strings drivers match on, most specific first.</param>
    public SpmiDevice(byte slave, string[] compatible)
    {
        Slave = slave;
        Compatible = compatible;
    }

    public byte Slave { get; }

    public string[] Compatible { get; }
}
