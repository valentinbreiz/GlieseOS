using GlieseOS.Drivers.Serial;

namespace GlieseOS.Drivers.Qualcomm;

/// <summary>
/// What a machine says of one of its serial lines on a serial engine, as the access object of
/// the line's node: its four pins and the device at its other end.
/// </summary>
internal sealed class GeniUartBoard
{
    /// <param name="engine">The serial engine's number in the SoC's first QUP wrapper, from 0.</param>
    /// <param name="device">The device at the other end.</param>
    /// <param name="bench">The registers of a bench, null on the machine itself.</param>
    public GeniUartBoard(uint engine, SerialDevice device, IRegisterProvider? bench)
    {
        Engine = engine;
        Device = device;
        Bench = bench;
    }

    public uint Engine { get; }

    /// <summary>The pin the device says it is ready on, and the one the processor does.</summary>
    public required uint ClearToSendPin { get; init; }

    public required uint ReadyPin { get; init; }

    /// <summary>The pin the processor sends on, and the one it listens on.</summary>
    public required uint SendPin { get; init; }

    public required uint ReceivePin { get; init; }

    /// <summary>The place of the engine among the four pins' functions.</summary>
    public required uint PinFunction { get; init; }

    public SerialDevice Device { get; }

    /// <summary>What the stages of the line's start are about, one of <see cref="DriverTrace"/>'s.</summary>
    public required string Topic { get; init; }

    /// <summary>The registers a bench puts in the place of the node's memory windows.</summary>
    public IRegisterProvider? Bench { get; }
}
