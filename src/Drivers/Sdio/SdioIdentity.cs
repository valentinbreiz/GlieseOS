using Cosmos.Kernel.HAL.DriverKit;

namespace GlieseOS.Drivers.Sdio;

/// <summary>
/// The identity of a card on an SDIO bus, for Cosmos's driver kit, which has no SDIO bus of
/// its own: the bus it sits on and who the card says made it. Path is
/// <c>sdio:bus-vendor:device</c>, the two numbers in hexadecimal.
/// </summary>
internal sealed class SdioIdentity : DeviceIdentity
{
    private readonly uint _functions;

    /// <param name="bus">The bus's name, the address of its controller's node.</param>
    /// <param name="vendor">Who made the card, as its tuples say.</param>
    /// <param name="device">Which card of theirs it is.</param>
    /// <param name="functions">How many functions it has.</param>
    public SdioIdentity(string bus, ushort vendor, ushort device, uint functions)
    {
        Vendor = vendor;
        Device = device;
        _functions = functions;
        Address = $"{bus}-{vendor:x4}:{device:x4}";
    }

    /// <inheritdoc/>
    public override string BusName => "sdio";

    /// <inheritdoc/>
    public override string Address { get; }

    public ushort Vendor { get; }

    public ushort Device { get; }

    /// <inheritdoc/>
    public override string Describe()
    {
        return $"vendor {Vendor:x4}, device {Device:x4}, {_functions} functions";
    }
}
