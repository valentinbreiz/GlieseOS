namespace GlieseOS.Drivers.Bench.Models;

/// <summary>
/// The WiFi hardware as a Pixel Watch 3 read it at the kernel's start, off the face of a
/// diagnostics build, put into the models: what the registers held before the drivers touched
/// them, what the controller and the chip say of themselves, and how soon the chip answered.
/// A bench that starts from it names the stages the watch named, figure for figure.
/// </summary>
internal static class WifiWatchState
{
    /// <summary>The core clock's register with the clock off: what its other bits read.</summary>
    private const uint CoreClockAtStart = 0x4220;

    /// <summary>The generator on the crystal, undivided, with bit 20 of its setting, which the drivers clear.</summary>
    private const uint GeneratorAtStart = 0x100000;

    /// <summary>The first data pin: a plain input pulled down, and one the sensor island can own (bit 11).</summary>
    private const uint DataPinAtStart = 0x801;

    /// <summary>What the controller says it can do, no voltage among it, and the version of Qualcomm's block.</summary>
    private const uint Capabilities = 0x3029C8B2;
    private const uint CoreVersion = 0x10000072;

    /// <summary>The bits of the state register that read set beside the levels of the card's lines.</summary>
    private const uint OtherStateBits = 0x000800F0;

    /// <summary>The chip's first register: a 4381, revision 1, package 2.</summary>
    private const uint ChipIdentity = 0x10214381;

    /// <param name="firstDataPin">The pin of the bus's data line 0.</param>
    public static void Apply(SdccClockModel clocks, PinControllerModel pins, SdControllerModel controller, WifiChipModel chip, uint firstDataPin)
    {
        clocks.CoreValue = CoreClockAtStart;
        clocks.ConfigValue = GeneratorAtStart;
        pins[firstDataPin] = DataPinAtStart;
        controller.Capabilities = Capabilities;
        controller.CoreVersion = CoreVersion;
        controller.OtherStateBits = OtherStateBits;
        chip.Identity = ChipIdentity;

        // The watch counted 28 commands, the fewest a start can send: the card was ready at
        // the first voltage it was told, its function and its clock at the first read, and
        // its tuples start with its maker's.
        chip.NotReadyAnswers = 0;
        chip.ReadyReadsBeforeReady = 0;
        chip.ClockReadsBeforeThere = 0;
        chip.MakerTupleFirst = true;
    }
}
