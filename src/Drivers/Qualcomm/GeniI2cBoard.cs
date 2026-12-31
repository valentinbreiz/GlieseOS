using GlieseOS.Drivers.I2c;

namespace GlieseOS.Drivers.Qualcomm;

/// <summary>
/// What a machine says of one of its I2C buses on a serial engine, as the access object of
/// the bus's node: the two pins the bus is wired to and the devices on it. A device tree
/// would say it in the node's properties and children; Cosmos publishes no node from one yet.
/// </summary>
internal sealed class GeniI2cBoard
{
    /// <param name="engine">The serial engine's number in the SoC's first QUP wrapper, from 0.</param>
    /// <param name="dataPin">The SoC's pin the bus's data line is on.</param>
    /// <param name="clockPin">The pin its clock line is on.</param>
    /// <param name="pinFunction">The place of the engine among the two pins' functions.</param>
    /// <param name="devices">The devices on the bus.</param>
    /// <param name="bench">The registers of a bench, null on the machine itself.</param>
    public GeniI2cBoard(uint engine, uint dataPin, uint clockPin, uint pinFunction, I2cDevice[] devices, IRegisterProvider? bench)
    {
        Engine = engine;
        DataPin = dataPin;
        ClockPin = clockPin;
        PinFunction = pinFunction;
        Devices = devices;
        Bench = bench;
    }

    public uint Engine { get; }

    public uint DataPin { get; }

    public uint ClockPin { get; }

    public uint PinFunction { get; }

    public I2cDevice[] Devices { get; }

    /// <summary>What the stages of the bus's start are about, one of <see cref="DriverTrace"/>'s.</summary>
    public string Topic { get; init; } = DriverTrace.Touch;

    /// <summary>The registers a bench puts in the place of the node's memory windows.</summary>
    public IRegisterProvider? Bench { get; }
}
