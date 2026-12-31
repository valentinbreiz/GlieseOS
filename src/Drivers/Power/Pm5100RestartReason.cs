using System;
using GlieseOS.Drivers.Spmi;

namespace GlieseOS.Drivers.Power;

/// <summary>
/// Why the watch restarts, for its bootloader: a byte in a memory of the PM5100 that outlives the
/// restart. The bootloader reads it as it starts and clears it. With none it starts the watch's
/// system, and asked for fastboot it waits there for a computer. It is what the watch's own system
/// writes for <c>adb reboot bootloader</c>.
/// </summary>
internal sealed class Pm5100RestartReason
{
    /// <summary>The memory's registers: how long it is, in parts of 32 bytes, and its first byte.</summary>
    private const ushort Memory = 0x7100;
    private const ushort Length = Memory + 0x44;
    private const ushort FirstByte = Memory + 0x40;
    private const int BytesPerPart = 32;

    /// <summary>The reason's byte: the reason is its seven upper bits, and the lowest is something else's.</summary>
    private const ushort Reason = Memory + 0x48;
    private const int ReasonShift = 1;
    private const byte OtherBit = 1;

    /// <summary>The reason the bootloader stays in fastboot for. 1, beside it, is its recovery.</summary>
    private const byte Fastboot = 2;

    private readonly SpmiAccess _chip;
    private readonly IDriverLog _log;

    /// <summary>The byte as it was before fastboot was asked for.</summary>
    private byte _before;

    public Pm5100RestartReason(SpmiAccess chip, IDriverLog log)
    {
        _chip = chip;
        _log = log;
    }

    /// <summary>The one of the machine the kernel runs on, null on one that has none.</summary>
    public static Pm5100RestartReason? Current { get; private set; }

    /// <summary>Makes it the machine's, or takes it away with null.</summary>
    public static void Use(Pm5100RestartReason? reason)
    {
        Current = reason;
    }

    /// <summary>Looks for the byte, and writes nothing. Thread context, one caller at a time: it is the battery's bus.</summary>
    /// <returns>Whether it is there.</returns>
    public bool Start()
    {
        Span<byte> length = stackalloc byte[1];
        SpmiStatus status = _chip.Read(Length, length);
        if (status != SpmiStatus.Done)
        {
            _log.Stage($"pm: no restart reason ({status})");
            return false;
        }

        if (FirstByte + (length[0] * BytesPerPart) <= Reason)
        {
            _log.Stage($"pm: no restart reason, a memory of {length[0]} parts");
            return false;
        }

        status = Read(out byte now);
        _log.Stage(status == SpmiStatus.Done ? $"pm: restart reason {now:X2}, a memory of {length[0]} parts" : $"pm: no restart reason ({status})");
        return status == SpmiStatus.Done;
    }

    /// <summary>
    /// Asks the bootloader to stay in fastboot at the next start, and reads back that it is asked.
    /// Whoever calls it restarts the watch right after, or takes it back. Thread context, one
    /// caller at a time.
    /// </summary>
    /// <returns>Null once it is asked; else what did not go well, with the byte as it was.</returns>
    public string? AskForFastboot()
    {
        SpmiStatus status = Read(out _before);
        if (status != SpmiStatus.Done)
        {
            return $"restart reason not read ({status})";
        }

        byte asked = (byte)((Fastboot << ReasonShift) | (_before & OtherBit));
        status = _chip.Write(Reason, asked);
        if (status != SpmiStatus.Done)
        {
            // A write whose end was not seen may have been made.
            TakeBack();
            return $"restart reason not written ({status})";
        }

        status = Read(out byte kept);
        if (status != SpmiStatus.Done || kept != asked)
        {
            TakeBack();
            return $"restart reason not kept ({status}, {kept:X2})";
        }

        return null;
    }

    /// <summary>Puts the byte back as it was: a watch that did not restart would go to fastboot at another time.</summary>
    public void TakeBack()
    {
        _chip.Write(Reason, _before);
    }

    private SpmiStatus Read(out byte reason)
    {
        Span<byte> read = stackalloc byte[1];
        read[0] = 0;
        SpmiStatus status = _chip.Read(Reason, read);
        reason = read[0];
        return status;
    }
}
