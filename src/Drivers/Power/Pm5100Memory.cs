using System;
using GlieseOS.Drivers.Spmi;

namespace GlieseOS.Drivers.Power;

/// <summary>
/// One of the PM5100's memories that nothing of the watch's own system names, the one at 0x8600
/// (<c>pm5100_sdam_23</c> in its device tree). They keep what they hold while the chip has the
/// battery, a restart included, as the one of <see cref="Pm5100RestartReason"/> does. It is only
/// looked at, to know whether something could be kept there. It is never written to.
/// </summary>
internal static class Pm5100Memory
{
    private const ushort Memory = 0x8600;
    private const ushort Length = Memory + 0x44;
    private const ushort FirstByte = Memory + 0x40;
    private const int BytesPerPart = 32;

    /// <summary>The first bytes say what the memory is, and are not to keep anything in.</summary>
    private const int HeadBytes = 8;

    /// <summary>The most parts such a memory has: its last registers are not bytes to keep.</summary>
    private const int MostParts = 4;

    /// <summary>Says in the log how long the memory is, how many of its bytes hold something, and whose it is to write to.</summary>
    /// <param name="chip">The power chip. Thread context, one caller at a time.</param>
    public static void Look(SpmiAccess chip, IDriverLog log)
    {
        log.Stage($"pm: looking at memory {Memory:X4}");
        Span<byte> read = stackalloc byte[ISpmiBus.MostBytes];
        SpmiStatus status = chip.Read(Length, read[..1]);
        int parts = read[0];
        if (status != SpmiStatus.Done || parts is 0 or > MostParts)
        {
            log.Stage(status == SpmiStatus.Done ? $"pm: memory {Memory:X4} of {parts} parts" : $"pm: no memory {Memory:X4} ({status})");
            return;
        }

        int held = 0;
        for (int at = HeadBytes; at < parts * BytesPerPart; at += read.Length)
        {
            status = chip.Read((ushort)(FirstByte + at), read);
            if (status != SpmiStatus.Done)
            {
                log.Stage($"pm: memory {Memory:X4} not read at {at} ({status})");
                return;
            }

            held += read.Length - read.Count((byte)0);
        }

        log.Stage($"pm: memory {Memory:X4}, {parts} parts, {held} bytes held, {(chip.Owns(Memory) ? "ours" : "not ours")}");
    }
}
