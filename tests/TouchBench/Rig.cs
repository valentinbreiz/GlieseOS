using GlieseOS.Drivers.Bench.Models;
using GlieseOS.Drivers.I2c;
using GlieseOS.Drivers.Qualcomm;
using GlieseOS.Drivers.Rotary;
using GlieseOS.Drivers.Touch;

namespace GlieseOS.Tests;

/// <summary>
/// The watch's touch hardware as models, and the kernel's own classes over them, put together
/// as the kernel's drivers put them together: the bus, then the controller on it.
/// </summary>
internal sealed class Rig
{
    /// <summary>The vote register as the firmware may leave it: the wrapper's two bus clocks on, the rest off.</summary>
    public const uint FirmwareVote = 0xC0;

    /// <summary>The vote register as a watch read it at the kernel's start: every clock of the bus voted for, and three votes of others.</summary>
    public const uint WatchVote = 0x10BE0;

    /// <summary>The serial engine of the touch controller's bus.</summary>
    private const uint TouchEngine = 1;

    public const uint DataPin = 10;
    public const uint ClockPin = 11;
    public const uint PinFunction = 1;

    /// <summary>The address of the bus's second device.</summary>
    public const byte PatternAddress = 0x24;

    /// <param name="vote">The clock votes when the kernel starts.</param>
    /// <param name="generatorConfig">The setting of the engine's clock generator then: 0 is the crystal.</param>
    public Rig(uint vote = FirmwareVote, uint generatorConfig = 0)
    {
        Clocks = new ClockControllerModel(Ledger, vote, generatorConfig);
        Pins = new PinControllerModel(Ledger);
        Touch = new TouchControllerModel { Record = true };
        Engine = new SerialEngineModel(Ledger, Clocks, Pins, DataPin, ClockPin, PinFunction, [Touch, Crown, Pattern]);

        GeniI2cBoard board = new(TouchEngine, DataPin, ClockPin, PinFunction, [new I2cDevice(Nt38350.ChipAddress, ["novatek,NVT-ts"])], bench: null);
        Bus = new Sw5100I2cBus(Engine, Clocks, Pins, board, Delay, Log);
        Chip = new Nt38350(Bus.Master, Delay, Log);
        CrownSensor = new Pat9126(Bus.Master, Delay, Log);
    }

    public BenchLedger Ledger { get; } = new();

    public ClockControllerModel Clocks { get; }

    public PinControllerModel Pins { get; }

    public TouchControllerModel Touch { get; }

    public CrownSensorModel Crown { get; } = new();

    public PatternSlave Pattern { get; } = new(PatternAddress);

    public SerialEngineModel Engine { get; }

    public FakeDelay Delay { get; } = new();

    public ListLog Log { get; } = new();

    public Sw5100I2cBus Bus { get; }

    public Nt38350 Chip { get; }

    public Pat9126 CrownSensor { get; }

    /// <summary>A rig whose bus and controller both started, with the controller's transfers so far forgotten.</summary>
    public static Rig Started()
    {
        Rig rig = new();
        Check.Null(rig.Bus.Start(), "the bus starts");
        Check.Null(rig.Chip.Start(), "the controller is found");
        rig.Touch.Transfers.Clear();
        return rig;
    }

    /// <summary>Checks the models saw nothing the watch would not forgive, and that the bus is released.</summary>
    public void CheckClean()
    {
        Check.That(Ledger.Violations.Count == 0, Ledger.Violations.Count == 0 ? "nothing the watch would not forgive" : $"the models refused: {string.Join("; ", Ledger.Violations)}");
        Check.That(!Engine.BusHeld, "the bus is released");
    }
}
