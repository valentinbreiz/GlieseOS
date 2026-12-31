namespace GlieseOS.Drivers.Qualcomm;

/// <summary>A way for a serial engine to run a line at a speed: which clock it takes, and what it divides it by.</summary>
/// <param name="Place">The clock's place in the table it was found in (<see cref="Sw5100UartClock"/>).</param>
/// <param name="Hertz">That clock's frequency.</param>
/// <param name="Divider">What the engine divides it by to get the clock it samples the line with.</param>
internal readonly record struct UartRate(uint Place, uint Hertz, uint Divider);
