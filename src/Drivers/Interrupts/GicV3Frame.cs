namespace GlieseOS.Drivers.Interrupts;

/// <summary>
/// What one processor's frames of a GICv3 held when they were read: who the processor is,
/// whether its frame is awake, and the state of its own 32 lines, the 16 it raises by
/// software and the 16 wired to it alone, the timers among them.
/// </summary>
internal sealed class GicV3Frame
{
    /// <summary>The low half of the frame's type register: bit 4 is set on the last frame.</summary>
    public uint Type { get; init; }

    /// <summary>The high half of it: the processor's affinity, as its own MPIDR gives it.</summary>
    public uint Affinity { get; init; }

    /// <summary>The wake register: bit 1 asks the frame to sleep, bit 2 says it does.</summary>
    public uint Waker { get; init; }

    /// <summary>A bit a line, set for a line of group 1. Reads 0 where the secure side keeps the groups to itself.</summary>
    public uint Group { get; init; }

    /// <summary>A bit a line, set for a line that is switched on.</summary>
    public uint Enabled { get; init; }

    /// <summary>A bit a line, set for a line that waits to be taken.</summary>
    public uint Pending { get; init; }

    /// <summary>A bit a line, set for a line that was taken and not ended.</summary>
    public uint Active { get; init; }

    /// <summary>The priorities of lines 16 to 19 and of lines 28 to 31, a byte a line, the lowest line in the lowest byte.</summary>
    public uint PrioritiesFrom16 { get; init; }
    public uint PrioritiesFrom28 { get; init; }

    /// <summary>Two bits a line for lines 16 to 31: the upper one is set for a line read on its edge.</summary>
    public uint Configuration { get; init; }
}
