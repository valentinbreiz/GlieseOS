using GlieseOS.Drivers.Rpm;

namespace GlieseOS.Drivers.Machine;

/// <summary>
/// The voltages of the Pixel Watch 3 the kernel asks the RPM for: those its drivers need and
/// the watch's own system asks for too. What the boot firmware had asked for is not leaned on
/// once the kernel speaks to the RPM. They are here alone, for the benches to try the very
/// requests the watch gets.
/// </summary>
internal static class PixelWatch3Supplies
{
    /// <summary>
    /// The laser of the crown's sensor, on line 28, which nothing else in the watch is on. The
    /// watch's own system gives it 3000 mV, within the 2904 to 3304 mV it holds the line to.
    /// </summary>
    public static RpmSupply CrownLaser { get; } = new("the crown's laser", line: 28, millivolts: 3000);

    /// <summary>
    /// The chip of the vibrator, on line 19, which its reset pin and the microphones are on as
    /// well. The watch's own system holds it to 1800 mV.
    /// </summary>
    public static RpmSupply Vibrator { get; } = new("the vibrator's chip", line: 19, millivolts: 1800);

    /// <summary>
    /// The bus of the WiFi chip, on line 17, which the watch's UWB chip is on as well. The
    /// watch's own system holds it to 1800 mV, and asks for a full load while the bus is used.
    /// </summary>
    public static RpmSupply WifiBus { get; } = new("the WiFi chip's bus", line: 17, millivolts: 1800);

    /// <summary>
    /// All of them, in the order they are asked for. The WiFi's comes last: where its line can
    /// be read, what the log says of it before it is asked for is what the RPM made of it by then.
    /// </summary>
    public static RpmSupply[] All => [CrownLaser, Vibrator, WifiBus];
}
