using System;
using System.Runtime.CompilerServices;

namespace GlieseOS.Timekeeping;

/// <summary>
/// Sets the clock the kernel counts from: what <see cref="DateTime.UtcNow"/> is, and so what
/// the dates of a server's certificate are checked against. Cosmos reads the machine's once at
/// the start and has nothing public to set it, so this moves the time it noted then. Nothing
/// is written to the machine.
/// </summary>
internal static class MachineClock
{
    private const string Rtc = "Cosmos.Kernel.HAL.ARM64.PL031Rtc, Cosmos.Kernel.HAL.ARM64";

    /// <summary>Has the kernel's clock say that time from now on.</summary>
    /// <returns>How far it was moved, in ticks. 0 when the kernel has no clock.</returns>
    public static long Set(DateTime utc)
    {
        object? rtc = Instance(null);
        if (rtc is null)
        {
            return 0;
        }

        long moved = utc.Ticks - DateTime.UtcNow.Ticks;
        SetBootTimeTicks(rtc, BootTimeTicks(rtc) + moved);
        return moved;
    }

    [UnsafeAccessor(UnsafeAccessorKind.StaticMethod, Name = "get_Instance")]
    [return: UnsafeAccessorType(Rtc)]
    private static extern object? Instance([UnsafeAccessorType(Rtc)] object? type);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "get_BootTimeTicks")]
    private static extern long BootTimeTicks([UnsafeAccessorType(Rtc)] object rtc);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_BootTimeTicks")]
    private static extern void SetBootTimeTicks([UnsafeAccessorType(Rtc)] object rtc, long ticks);
}
