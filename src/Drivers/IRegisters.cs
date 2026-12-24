namespace GlieseOS.Drivers;

/// <summary>
/// A block of 32-bit registers, each named by its offset in the block. On the watch it is a
/// register window of Cosmos's driver kit (<see cref="KitRegisters"/>); on the bench, a model
/// of the hardware. What talks to hardware is written against this, so the same code runs on
/// both.
/// </summary>
internal interface IRegisters
{
    /// <summary>Reads the register at <paramref name="offset"/>.</summary>
    uint Read32(uint offset);

    /// <summary>Writes <paramref name="value"/> to the register at <paramref name="offset"/>.</summary>
    void Write32(uint offset, uint value);
}
