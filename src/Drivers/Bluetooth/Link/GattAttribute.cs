namespace GlieseOS.Drivers.Bluetooth.Link;

/// <summary>One line of the table a phone reads a device's services in.</summary>
/// <param name="Type">What it is, a number of 2 or 16 bytes, its lowest first.</param>
/// <param name="Value">What it holds. A phone that writes to it is heard by <see cref="AttributeWriter"/>, and changes nothing here.</param>
internal sealed record GattAttribute(byte[] Type, byte[] Value, GattAccess Access)
{
    /// <summary>For the line that starts a service, the last line of that service; 0 for any other.</summary>
    public ushort LastOfService { get; set; }
}
