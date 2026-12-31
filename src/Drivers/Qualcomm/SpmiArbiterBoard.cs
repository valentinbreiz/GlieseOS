using GlieseOS.Drivers.Spmi;

namespace GlieseOS.Drivers.Qualcomm;

/// <summary>
/// What a machine says of its SPMI bus, as the access object of the bus's node: which of the
/// arbiter's users the processor is, and the devices on the bus.
/// </summary>
internal sealed class SpmiArbiterBoard
{
    /// <param name="environment">The number the arbiter knows the processor by, its execution environment.</param>
    /// <param name="devices">The devices on the bus.</param>
    /// <param name="bench">The registers of a bench, null on the machine itself.</param>
    public SpmiArbiterBoard(uint environment, SpmiDevice[] devices, IRegisterProvider? bench)
    {
        Environment = environment;
        Devices = devices;
        Bench = bench;
    }

    public uint Environment { get; }

    public SpmiDevice[] Devices { get; }

    /// <summary>
    /// The peripherals the kernel may write to, a device's number then a peripheral's: none,
    /// unless the machine names them. The rest of a power chip is only read.
    /// </summary>
    public ushort[] Writable { get; init; } = [];

    /// <summary>The registers a bench puts in the place of the node's memory windows.</summary>
    public IRegisterProvider? Bench { get; }
}
