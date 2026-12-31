namespace GlieseOS.Drivers.Qualcomm;

/// <summary>
/// What a machine says of one of its SD controllers and of the chip soldered on it, as the
/// access object of the controller's node: the pins the bus is wired to and the pins that
/// power the chip and wake it. A device tree would say it in the node's properties; Cosmos
/// publishes no node from one yet.
/// </summary>
internal sealed class SdhciMsmBoard
{
    /// <param name="clockPin">The SoC's pin the bus's clock is on.</param>
    /// <param name="commandPin">The pin its command line is on.</param>
    /// <param name="dataPins">The pins of its data lines, line 0 first.</param>
    /// <param name="pinFunction">The place of the controller among those pins' functions.</param>
    /// <param name="powerPin">The pin that turns the chip on when it is high.</param>
    /// <param name="wakePin">The pin the processor wakes the chip with, held low.</param>
    /// <param name="hostWakePin">The pin the chip wakes the processor with, an input.</param>
    /// <param name="bench">The registers of a bench, null on the machine itself.</param>
    public SdhciMsmBoard(uint clockPin, uint commandPin, uint[] dataPins, uint pinFunction, uint powerPin, uint wakePin, uint hostWakePin, IRegisterProvider? bench)
    {
        ClockPin = clockPin;
        CommandPin = commandPin;
        DataPins = dataPins;
        PinFunction = pinFunction;
        PowerPin = powerPin;
        WakePin = wakePin;
        HostWakePin = hostWakePin;
        Bench = bench;
    }

    public uint ClockPin { get; }

    public uint CommandPin { get; }

    public uint[] DataPins { get; }

    public uint PinFunction { get; }

    public uint PowerPin { get; }

    public uint WakePin { get; }

    public uint HostWakePin { get; }

    /// <summary>The line of the power chip the bus has its voltage from, 0 when it is not known: named when the bus does not start.</summary>
    public uint SupplyLine { get; init; }

    /// <summary>The registers a bench puts in the place of the node's memory windows.</summary>
    public IRegisterProvider? Bench { get; }
}
