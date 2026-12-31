namespace GlieseOS.Drivers.Bluetooth;

/// <summary>What a Bluetooth controller says it is.</summary>
/// <param name="Specification">The version of the specification it follows, by its number there: 12 is 5.3.</param>
/// <param name="Revision">Its maker's number for the version of what it runs.</param>
/// <param name="Subversion">Its maker's number for the radio's half of it.</param>
/// <param name="Maker">Its maker's number: 15 is Broadcom.</param>
internal readonly record struct BluetoothVersion(byte Specification, ushort Revision, ushort Subversion, ushort Maker)
{
    public override string ToString()
    {
        return $"{Specification:X2} {Revision:X4} {Subversion:X4}, maker {Maker}";
    }
}
