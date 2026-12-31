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

    /// <summary>
    /// Lets time pass between two looks at something that takes long: a driver that runs on a
    /// thread of its own gives the processor up meanwhile.
    /// </summary>
    /// <param name="microseconds">The least time to let pass.</param>
    /// <returns>The time that passed, in microseconds: a thread that slept wakes when it can.</returns>
    uint Pause(uint microseconds);
}
