using System;
using GlieseOS.Drivers.Spmi;

namespace GlieseOS.Drivers.Power;

/// <summary>
/// A pin of the PM5100, made a plain output at 1.8 V: the power chip has some of its own, and the
/// watch holds the chip of its vibrator stopped with one. The pin is a peripheral of the power
/// chip, and the only ones that can be written to are those the machine's description names.
/// </summary>
internal sealed class Pm5100Pin
{
    /// <summary>The first pin's registers. Each pin is a peripheral, its number counted from 1.</summary>
    private const ushort FirstPin = 0x8800;
    private const byte MostPins = 32;

    // A pin's registers.
    private const ushort Kind = 0x04;
    private const ushort Mode = 0x40;
    private const ushort Supply = 0x41;
    private const ushort Level = 0x44;
    private const ushort Drive = 0x45;
    private const ushort Switch = 0x46;

    /// <summary>What a pin says it is, and the two sorts of them whose registers are these.</summary>
    private const byte PinKind = 0x10;
    private const byte LowVoltageSort = 0x10;
    private const byte MediumVoltageSort = 0x11;

    private const byte Output = 1;
    private const byte High = 1 << 7;
    private const byte On = 1 << 7;

    /// <summary>The second of the supplies a pin can be on: 1.8 V, from line 19.</summary>
    private const byte LineSupply = 1;

    /// <summary>In the drive: how strong it is, of which 0 is not at all, and the weakest.</summary>
    private const byte StrengthMask = 0x3;
    private const byte Weakest = 1;

    private readonly SpmiAccess _chip;
    private readonly byte _number;
    private readonly ushort _at;

    /// <param name="number">The pin's number, from 1.</param>
    public Pm5100Pin(SpmiAccess chip, byte number)
    {
        ArgumentOutOfRangeException.ThrowIfZero(number);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(number, MostPins);
        _chip = chip;
        _number = number;
        _at = (ushort)(FirstPin + ((number - 1) * ISpmiBus.PeripheralBytes));
    }

    /// <summary>The pin that lets the vibrator's chip run, null on a machine without one.</summary>
    public static Pm5100Pin? VibratorReset { get; private set; }

    /// <summary>Makes a pin the one that lets the vibrator's chip run, or takes it away with null.</summary>
    public static void UseForVibrator(Pm5100Pin? pin)
    {
        VibratorReset = pin;
    }

    /// <summary>
    /// Makes the pin an output at that level. The level is set before the pin starts to drive, so
    /// what is on it never sees the other one. Thread context, one caller at a time: it is the
    /// battery's bus.
    /// </summary>
    /// <param name="before">What the pin's registers were, for the log.</param>
    /// <returns>Null once it is done, else what did not go well.</returns>
    public string? Set(bool high, out string before)
    {
        before = "not read";
        Span<byte> kind = stackalloc byte[2];
        Span<byte> was = stackalloc byte[Switch - Mode + 1];
        SpmiStatus status = _chip.Read((ushort)(_at + Kind), kind);
        status = status == SpmiStatus.Done ? _chip.Read((ushort)(_at + Mode), was) : status;
        if (status != SpmiStatus.Done)
        {
            return $"pin {_number} not read ({status})";
        }

        before = $"{kind[0]:X2} {kind[1]:X2}, {Convert.ToHexString(was)}";
        if (kind[0] != PinKind || kind[1] is not (LowVoltageSort or MediumVoltageSort))
        {
            return $"pin {_number} of another kind ({kind[0]:X2} {kind[1]:X2})";
        }

        byte strength = (byte)(was[Drive - Mode] & StrengthMask);
        status = _chip.Write((ushort)(_at + Supply), LineSupply);
        status = status == SpmiStatus.Done ? _chip.Write((ushort)(_at + Drive), strength == 0 ? Weakest : strength) : status;
        status = status == SpmiStatus.Done ? _chip.Write((ushort)(_at + Level), high ? High : (byte)0) : status;
        status = status == SpmiStatus.Done ? _chip.Write((ushort)(_at + Mode), Output) : status;
        status = status == SpmiStatus.Done ? _chip.Write((ushort)(_at + Switch), On) : status;
        return status == SpmiStatus.Done ? null : $"pin {_number} not written ({status})";
    }
}
