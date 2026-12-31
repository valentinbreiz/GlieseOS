using System;
using GlieseOS.Drivers.Spmi;

namespace GlieseOS.Drivers.Power;

/// <summary>
/// The PM5100's low-dropout lines, the voltages it gives the watch's parts, as the chip's
/// second half on the bus says they are. This reads them and writes nothing: the RPM is the
/// one that sets them, for whoever asks it.
/// <para>
/// Where a line's registers are is that of the maker's chips of the same age; the watch's own
/// sources do not say it. Hence a line whose voltage is known is read as well
/// (<see cref="KnownLine"/>). On the watch none is read, that one included: the
/// bus's map has nothing there.
/// </para>
/// </summary>
internal sealed class Pm5100Lines
{
    /// <summary>The line that is always on in the watch, at 1800 mV: it feeds the crown's sensor.</summary>
    public const uint KnownLine = 21;

    /// <summary>The first line's registers, and those of a line.</summary>
    private const ushort FirstLine = 0x4000;
    private const ushort Kind = 0x04;
    private const ushort Status = 0x08;
    private const ushort Voltage = 0x40;
    private const ushort Switch = 0x46;
    private const byte On = 1 << 7;

    /// <summary>The most lines such a chip has.</summary>
    private const uint MostLines = 32;

    private readonly SpmiAccess _chip;

    public Pm5100Lines(SpmiAccess chip)
    {
        _chip = chip;
    }

    /// <summary>The lines of the machine the kernel runs on, null on one without.</summary>
    public static Pm5100Lines? Current { get; private set; }

    /// <summary>Makes a chip's lines the machine's, or takes them away with null.</summary>
    public static void Use(Pm5100Lines? lines)
    {
        Current = lines;
    }

    /// <summary>
    /// Says how a line is now, with the bytes it was read from: which kind it is, its status,
    /// its voltage and its switch. Thread context, one caller at a time: it is the battery's bus.
    /// </summary>
    /// <param name="line">The line's number, from 1.</param>
    public string Describe(uint line)
    {
        ArgumentOutOfRangeException.ThrowIfZero(line);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(line, MostLines);
        ushort at = (ushort)(FirstLine + ((line - 1) * ISpmiBus.PeripheralBytes));
        Span<byte> kind = stackalloc byte[2];
        Span<byte> status = stackalloc byte[1];
        Span<byte> voltage = stackalloc byte[2];
        Span<byte> power = stackalloc byte[1];
        SpmiStatus read = _chip.Read((ushort)(at + Kind), kind);
        read = read == SpmiStatus.Done ? _chip.Read((ushort)(at + Status), status) : read;
        read = read == SpmiStatus.Done ? _chip.Read((ushort)(at + Voltage), voltage) : read;
        read = read == SpmiStatus.Done ? _chip.Read((ushort)(at + Switch), power) : read;
        return read == SpmiStatus.Done
            ? $"line {line} {((power[0] & On) != 0 ? "on" : "off")}, {voltage[0] | (voltage[1] << 8)} mV ({kind[0]:X2} {kind[1]:X2}, {status[0]:X2}, {power[0]:X2})"
            : $"line {line} not read ({read})";
    }
}
