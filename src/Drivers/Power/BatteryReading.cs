namespace GlieseOS.Drivers.Power;

/// <summary>What the power chip said of the battery at one moment: its registers, and what they come to.</summary>
internal sealed class BatteryReading
{
    /// <summary>One step of the gauge: 194.63 microvolts, or 61.03 microamperes, both counted in hundredths.</summary>
    private const long VoltageStep = 19463;
    private const long CurrentStep = 6103;
    private const long StepsPerMillivolt = 100000;
    private const long StepsPerMicroampere = 100;

    /// <summary>In the gauge's first status: it measures. In its second: it finds no battery.</summary>
    private const byte GaugeRuns = 1 << 7;
    private const byte BatteryMissing = 1 << 2;

    /// <summary>In the gauge's own switch: it is on.</summary>
    private const byte GaugeSwitch = 1 << 7;

    /// <summary>In the charger's state register: the state. In its input's: something is plugged in.</summary>
    private const byte StateMask = 0x7;
    private const byte PluggedIn = 1 << 0;

    /// <summary>The gauge's three status registers, and its switch.</summary>
    public required byte Status1 { get; init; }
    public required byte Status2 { get; init; }
    public required byte Status3 { get; init; }
    public required byte Switch { get; init; }

    /// <summary>The last measures, each the average of a burst: a voltage, and a current with its sign.</summary>
    public required ushort Voltage { get; init; }
    public required short Current { get; init; }

    /// <summary>The same two as the chip measured them when it was turned on, before the machine drew anything.</summary>
    public required ushort VoltageAtPowerOn { get; init; }
    public required short CurrentAtPowerOn { get; init; }

    /// <summary>The charger's state register, the lines of its input, the path the machine is fed by, and how it finds the battery's temperature.</summary>
    public required byte Charger { get; init; }
    public required byte Input { get; init; }
    public required byte PowerPath { get; init; }
    public required byte Temperature { get; init; }

    /// <summary>The registers the chip did not let read, with why: they are 0 here. Empty when all were read.</summary>
    public required string Lost { get; init; }

    public bool GaugeIsOn => (Switch & GaugeSwitch) != 0;

    public bool GaugeMeasures => (Status1 & GaugeRuns) != 0;

    public bool HasBattery => (Status2 & BatteryMissing) == 0;

    public bool IsPluggedIn => (Input & PluggedIn) != 0;

    public ChargerState ChargerState => (ChargerState)(Charger & StateMask);

    public int Millivolts => MillivoltsOf(Voltage);

    /// <summary>The current, in microamperes: out of the battery above zero, into it below.</summary>
    public int Microamperes => MicroamperesOf(Current);

    public int MillivoltsAtPowerOn => MillivoltsOf(VoltageAtPowerOn);

    public int MicroamperesAtPowerOn => MicroamperesOf(CurrentAtPowerOn);

    private static int MillivoltsOf(ushort steps)
    {
        return (int)(((steps * VoltageStep) + (StepsPerMillivolt / 2)) / StepsPerMillivolt);
    }

    private static int MicroamperesOf(short steps)
    {
        return (int)(steps * CurrentStep / StepsPerMicroampere);
    }
}
