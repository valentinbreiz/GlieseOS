using GlieseOS.Drivers.Sdio;

namespace GlieseOS.Drivers.Wifi;

/// <summary>
/// One of the blocks on the chip's own bus (its processor, its SDIO side, its common
/// registers), as the chip's table of them describes it: what it is, where its registers
/// are, and where its wrapper is, the registers that reset it and give it its clock.
/// </summary>
internal sealed class BcmCore
{
    /// <summary>The numbers of the blocks the driver looks for.</summary>
    public const uint Common = 0x800;
    public const uint Power = 0x827;
    public const uint SdioDevice = 0x829;
    public const uint Processor = 0x83E;

    /// <summary>A wrapper's registers: the block's own control bits, and its reset.</summary>
    private const uint Control = 0x408;
    private const uint ResetControl = 0x800;
    private const uint ResetStatus = 0x804;

    /// <summary>In the control bits: the clock, and the clock forced through the gates; in the reset register: held in reset.</summary>
    private const uint ClockOn = 0x1;
    private const uint ClockForced = 0x2;
    private const uint InReset = 0x1;

    /// <summary>What three registers of a wrapper that is not there read.</summary>
    private const uint Nothing = 0xFFFFFFFF;

    /// <summary>How long pending accesses are waited for, the time a reset is held, and how many times it is let go.</summary>
    private const uint PendingWaitMicroseconds = 300;
    private const uint LongPendingWaitMicroseconds = 10000;
    private const uint PendingStepMicroseconds = 10;
    private const uint ResetHoldMicroseconds = 10;
    private const uint AfterMicroseconds = 1;
    private const int ReleaseTries = 10;

    public BcmCore(uint number, uint revision, uint registers, uint[] wrappers)
    {
        Number = number;
        Revision = revision;
        Registers = registers;
        Wrappers = wrappers;
    }

    /// <summary>What the block is.</summary>
    public uint Number { get; }

    public uint Revision { get; }

    /// <summary>Where its registers start on the chip's bus.</summary>
    public uint Registers { get; }

    /// <summary>Where its wrappers are, the first one first; empty for a block with none.</summary>
    public uint[] Wrappers { get; }

    /// <summary>Whether the block has its clock and is out of reset.</summary>
    public SdioStatus IsUp(BcmBackplane bus, out bool up)
    {
        up = false;
        if (Wrappers.Length == 0)
        {
            return SdioStatus.Done;
        }

        SdioStatus status = bus.Read32(Wrappers[0] + Control, out uint control);
        uint reset = 0;
        if (status == SdioStatus.Done)
        {
            status = bus.Read32(Wrappers[0] + ResetControl, out reset);
        }

        up = (control & (ClockOn | ClockForced)) == ClockOn && (reset & InReset) == 0;
        return status;
    }

    /// <summary>Reads the control and the reset registers of the block's first wrapper, for a log.</summary>
    public SdioStatus ReadWrapper(BcmBackplane bus, out uint control, out uint reset)
    {
        control = 0;
        reset = 0;
        if (Wrappers.Length == 0)
        {
            return SdioStatus.Done;
        }

        SdioStatus status = bus.Read32(Wrappers[0] + Control, out control);
        return status == SdioStatus.Done ? bus.Read32(Wrappers[0] + ResetControl, out reset) : status;
    }

    /// <summary>Resets the block and lets it go again, through each of its wrappers, the last one first.</summary>
    /// <param name="bits">Control bits of the block's own, set during the reset and after it.</param>
    /// <param name="resetBits">Control bits set during the reset only.</param>
    /// <param name="reached">False when the block's first wrapper reads as if nothing were there, and so was left alone.</param>
    public SdioStatus Reset(BcmBackplane bus, IDelay delay, uint bits, uint resetBits, out bool reached)
    {
        reached = false;
        SdioStatus status = SdioStatus.Done;
        for (int i = Wrappers.Length - 1; i >= 0 && status == SdioStatus.Done; i--)
        {
            status = Reset(bus, delay, Wrappers[i], bits, resetBits, out reached);
        }

        return status;
    }

    /// <summary>Puts the block in reset and leaves it there, with the control bits given.</summary>
    public SdioStatus Disable(BcmBackplane bus, IDelay delay, uint bits)
    {
        if (Wrappers.Length == 0)
        {
            return SdioStatus.Done;
        }

        uint wrapper = Wrappers[0];
        SdioStatus status = bus.Read32(wrapper + ResetControl, out uint reset);
        if (status != SdioStatus.Done || (reset & InReset) != 0)
        {
            return status;
        }

        status = WaitNothingPending(bus, delay, wrapper, PendingWaitMicroseconds, out uint pending);
        if (status == SdioStatus.Done && pending != 0)
        {
            status = WaitNothingPending(bus, delay, wrapper, LongPendingWaitMicroseconds, out _);
        }

        if (status == SdioStatus.Done)
        {
            status = bus.Write32(wrapper + ResetControl, InReset);
        }

        if (status == SdioStatus.Done)
        {
            status = bus.Read32(wrapper + ResetControl, out _);
        }

        delay.Wait(AfterMicroseconds);
        if (status == SdioStatus.Done)
        {
            status = bus.Write32(wrapper + Control, bits);
        }

        if (status == SdioStatus.Done)
        {
            status = bus.Read32(wrapper + Control, out _);
        }

        delay.Wait(ResetHoldMicroseconds);
        return status;
    }

    private static SdioStatus Reset(BcmBackplane bus, IDelay delay, uint wrapper, uint bits, uint resetBits, out bool reached)
    {
        // A wrapper that is not there reads all ones everywhere, and is left alone.
        reached = false;
        SdioStatus status = bus.Read32(wrapper + ResetStatus, out uint pending);
        if (status == SdioStatus.Done && pending == Nothing)
        {
            status = bus.Read32(wrapper + Control, out uint control);
            uint reset = 0;
            if (status == SdioStatus.Done && control == Nothing)
            {
                status = bus.Read32(wrapper + ResetControl, out reset);
            }

            if (status != SdioStatus.Done || (control == Nothing && reset == Nothing))
            {
                return status;
            }
        }

        reached = status == SdioStatus.Done;
        if (status == SdioStatus.Done)
        {
            status = WaitNothingPending(bus, delay, wrapper, PendingWaitMicroseconds, out _);
        }

        if (status == SdioStatus.Done)
        {
            status = bus.Write32(wrapper + ResetControl, InReset);
        }

        delay.Wait(ResetHoldMicroseconds);
        if (status == SdioStatus.Done)
        {
            status = WaitNothingPending(bus, delay, wrapper, PendingWaitMicroseconds, out _);
        }

        if (status == SdioStatus.Done)
        {
            status = bus.Write32(wrapper + Control, bits | resetBits | ClockForced | ClockOn);
        }

        if (status == SdioStatus.Done)
        {
            status = bus.Read32(wrapper + Control, out _);
        }

        if (status == SdioStatus.Done)
        {
            status = WaitNothingPending(bus, delay, wrapper, PendingWaitMicroseconds, out _);
        }

        // The reset is let go, again while it still reads held.
        for (int i = 1; i < ReleaseTries && status == SdioStatus.Done; i++)
        {
            status = bus.Read32(wrapper + ResetControl, out uint held);
            if (status != SdioStatus.Done || held == 0)
            {
                break;
            }

            status = WaitNothingPending(bus, delay, wrapper, PendingWaitMicroseconds, out _);
            if (status == SdioStatus.Done)
            {
                status = bus.Write32(wrapper + ResetControl, 0);
            }

            if (status == SdioStatus.Done)
            {
                status = WaitNothingPending(bus, delay, wrapper, PendingWaitMicroseconds, out _);
            }
        }

        if (status == SdioStatus.Done)
        {
            status = bus.Write32(wrapper + Control, bits | ClockOn);
        }

        if (status == SdioStatus.Done)
        {
            status = bus.Read32(wrapper + Control, out _);
        }

        delay.Wait(AfterMicroseconds);
        return status;
    }

    /// <summary>Waits for the accesses a block still has under way, for as long as given; what is still pending is handed back, not judged.</summary>
    private static SdioStatus WaitNothingPending(BcmBackplane bus, IDelay delay, uint wrapper, uint microseconds, out uint pending)
    {
        pending = 0;
        for (uint waited = 0; waited <= microseconds; waited += PendingStepMicroseconds)
        {
            SdioStatus status = bus.Read32(wrapper + ResetStatus, out pending);
            if (status != SdioStatus.Done || pending == 0)
            {
                return status;
            }

            delay.Wait(PendingStepMicroseconds);
        }

        return SdioStatus.Done;
    }
}
