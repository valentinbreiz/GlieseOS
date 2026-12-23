namespace GlieseOS.Drivers;

/// <summary>
/// How a driver lets time pass: for a register that needs a moment, and between two readings
/// of a status. On the watch it is the driver kit's busy wait, which needs no interrupt; on
/// the bench it only counts.
/// </summary>
internal interface IDelay
{
    /// <summary>Returns once <paramref name="microseconds"/> have passed.</summary>
    void Wait(uint microseconds);
}
