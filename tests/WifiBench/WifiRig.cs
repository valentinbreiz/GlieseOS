using GlieseOS.Drivers.Bench;
using GlieseOS.Drivers.Qualcomm;
using GlieseOS.Drivers.Wifi;

namespace GlieseOS.Tests;

/// <summary>
/// The watch's WiFi hardware as models, and the kernel's own classes over them, put together
/// as the kernel's drivers put them together: the bus with its card, then the chip behind it.
/// </summary>
internal sealed class WifiRig
{
    public const uint ClockPin = 79;
    public const uint CommandPin = 78;
    public const uint PinFunction = 1;
    public const uint PowerPin = 33;
    public const uint WakePin = 42;
    public const uint HostWakePin = 8;

    public static readonly uint[] DataPins = [74, 75, 76, 77];

    /// <param name="withChip">False for a bus with nothing soldered on it.</param>
    public WifiRig(bool withChip = true)
    {
        Clocks = new SdccClockModel(Ledger);
        Pins = new PinControllerModel(Ledger, PinControllerModel.SocPinCount);
        Chip = new WifiChipModel(Ledger, Pins, PowerPin, () => Delay.Total);
        Controller = new SdControllerModel(Ledger, Clocks, Pins, withChip ? Chip : null, ClockPin, CommandPin, DataPins, PinFunction);

        SdhciMsmBoard board = new(ClockPin, CommandPin, DataPins, PinFunction, PowerPin, WakePin, HostWakePin, bench: null);
        Bus = new Sw5100SdioBus(Controller, Clocks, Pins, board, Delay, Log);
        Wifi = new Bcm4381(Bus.Card, Delay, Log);
    }

    public BenchLedger Ledger { get; } = new();

    public SdccClockModel Clocks { get; }

    public PinControllerModel Pins { get; }

    public WifiChipModel Chip { get; }

    public SdControllerModel Controller { get; }

    public FakeDelay Delay { get; } = new();

    public ListLog Log { get; } = new();

    public Sw5100SdioBus Bus { get; }

    public Bcm4381 Wifi { get; }

    /// <summary>A rig whose bus started and whose card was found.</summary>
    public static WifiRig Started()
    {
        WifiRig rig = new();
        Check.Null(rig.Bus.Start(), "the bus starts and the card is found");
        return rig;
    }

    /// <summary>Checks the models saw nothing the watch would not forgive, and that nothing raises an interrupt.</summary>
    public void CheckClean()
    {
        Check.That(Ledger.Violations.Count == 0, Ledger.Violations.Count == 0 ? "nothing the watch would not forgive" : $"the models refused: {string.Join("; ", Ledger.Violations)}");
        Check.That(!Controller.RaisesInterrupts, "the controller raises no interrupt, which nothing would handle");
    }
}
