using GlieseOS.Drivers.Rpm;

namespace GlieseOS.Drivers.Machine;

/// <summary>
/// The voltages of the Pixel Watch 3 the kernel has turned on. There is one: every other part
/// the kernel uses has its voltage from the watch's boot firmware. It is here alone, for the
/// benches to try the very request the watch gets.
/// </summary>
internal static class PixelWatch3Supplies
{
    /// <summary>
    /// The laser of the crown's sensor, on line 28, which nothing else in the watch is on. The
    /// watch's own system gives it 3000 mV, within the 2904 to 3304 mV it holds the line to.
    /// </summary>
    public static RpmSupply CrownLaser { get; } = new("the crown's laser", line: 28, millivolts: 3000);
}
