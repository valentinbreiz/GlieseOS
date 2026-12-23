namespace GlieseOS.Drivers.Qualcomm;

/// <summary>The resistor a pin of the SoC is held with, as its control register encodes it.</summary>
internal enum PinPull
{
    None = 0,
    Down = 1,
    Keeper = 2,
    Up = 3,
}
