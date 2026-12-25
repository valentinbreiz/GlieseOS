using System;

namespace GlieseOS.Drivers.Qualcomm;

/// <summary>
/// The pins of the SW5100, through its pin controller (TLMM): what a pin is used for, how it
/// is held, and its level when it is a plain input or output. Each pin has a control register
/// of its own, 0x1000 bytes after the one before, and a level register right after it.
/// </summary>
internal sealed class Sw5100Pins
{
    /// <summary>The distance between two pins' registers.</summary>
    private const uint PinStride = 0x1000;

    /// <summary>The pull, in bits 1:0 of the control register.</summary>
    private const uint PullMask = 0x3;

    /// <summary>The function, in bits 5:2: 0 is a plain input or output.</summary>
    private const int FunctionShift = 2;
    private const uint FunctionMask = 0xF;

    /// <summary>The drive strength, in bits 8:6: 0 is 2 mA, and each step adds 2 mA up to 16.</summary>
    private const int DriveShift = 6;
    private const uint DriveMask = 0x7;
    private const uint WeakestDrive = 2;
    private const uint StrongestDrive = 16;

    /// <summary>A pin's level register, and its bits: what the pin reads, and what it drives as an output.</summary>
    private const uint LevelRegister = 0x4;
    private const uint LevelRead = 1u << 0;
    private const uint LevelDriven = 1u << 1;

    /// <summary>Set when the pin drives its line as a plain output.</summary>
    private const uint OutputEnable = 1u << 9;

    /// <summary>
    /// Reads 1 on a pin the sensor island can own; the bit after it then gives the pin to the
    /// application processor.
    /// </summary>
    private const uint IslandCapable = 1u << 11;
    private const uint OwnedByProcessor = 1u << 12;

    /// <summary>The pins the SoC has.</summary>
    private const uint PinCount = 112;

    /// <summary>The pins that belong to the secure world: reading one of their registers stops the machine.</summary>
    private static readonly uint[] s_reserved = [0, 1, 2, 3, 9, 111];

    private readonly IRegisters _registers;

    /// <param name="registers">The pin controller's registers, from its base.</param>
    public Sw5100Pins(IRegisters registers)
    {
        _registers = registers;
    }

    /// <summary>Gives a pin to one of its functions, at 2 mA, held as <paramref name="pull"/> says.</summary>
    /// <param name="pin">The pin's number.</param>
    /// <param name="function">The function's place among the pin's, 0 being a plain input.</param>
    /// <exception cref="ArgumentOutOfRangeException">The SoC has no such pin, or it is the secure world's.</exception>
    public void UseFunction(uint pin, uint function, PinPull pull)
    {
        UseFunction(pin, function, pull, WeakestDrive);
    }

    /// <summary>Gives a pin to one of its functions, driven as strongly as <paramref name="milliamperes"/> says.</summary>
    /// <param name="pin">The pin's number.</param>
    /// <param name="function">The function's place among the pin's, 0 being a plain input.</param>
    /// <param name="milliamperes">The drive strength: an even number from 2 to 16.</param>
    /// <exception cref="ArgumentOutOfRangeException">The SoC has no such pin, it is the secure world's, or it has no such strength.</exception>
    public void UseFunction(uint pin, uint function, PinPull pull, uint milliamperes)
    {
        ThrowIfNotOurs(pin);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(function, FunctionMask);
        Write(pin, function, pull, milliamperes, output: false);
    }

    /// <summary>
    /// Makes a pin a plain output at 2 mA, with no pull. The level is set before the pin
    /// starts to drive, so the line never sees the other one.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The SoC has no such pin, or it is the secure world's.</exception>
    public void DriveOutput(uint pin, bool high)
    {
        ThrowIfNotOurs(pin);
        SetLevel(pin, high);
        Write(pin, function: 0, PinPull.None, WeakestDrive, output: true);
    }

    /// <summary>Changes the level of a pin that is already an output.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The SoC has no such pin, or it is the secure world's.</exception>
    public void SetLevel(uint pin, bool high)
    {
        ThrowIfNotOurs(pin);
        uint offset = (pin * PinStride) + LevelRegister;
        uint level = _registers.Read32(offset);
        _registers.Write32(offset, high ? level | LevelDriven : level & ~LevelDriven);
    }

    /// <summary>Whether a pin reads high.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The SoC has no such pin, or it is the secure world's.</exception>
    public bool IsHigh(uint pin)
    {
        ThrowIfNotOurs(pin);
        return (_registers.Read32((pin * PinStride) + LevelRegister) & LevelRead) != 0;
    }

    /// <summary>A pin's control register, for a log.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The SoC has no such pin, or it is the secure world's.</exception>
    public uint Control(uint pin)
    {
        ThrowIfNotOurs(pin);
        return _registers.Read32(pin * PinStride);
    }

    private void Write(uint pin, uint function, PinPull pull, uint milliamperes, bool output)
    {
        if (milliamperes < WeakestDrive || milliamperes > StrongestDrive || milliamperes % 2 != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(milliamperes), "A pin drives an even number of milliamperes, from 2 to 16.");
        }

        uint offset = pin * PinStride;
        uint control = _registers.Read32(offset);
        control &= ~(PullMask | (FunctionMask << FunctionShift) | (DriveMask << DriveShift) | OutputEnable);
        control |= (uint)pull | (function << FunctionShift) | (((milliamperes / 2) - 1) << DriveShift);
        if (output)
        {
            control |= OutputEnable;
        }

        if ((control & IslandCapable) != 0)
        {
            control |= OwnedByProcessor;
        }

        _registers.Write32(offset, control);
    }

    private static void ThrowIfNotOurs(uint pin)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(pin, PinCount);
        for (int i = 0; i < s_reserved.Length; i++)
        {
            if (s_reserved[i] == pin)
            {
                throw new ArgumentOutOfRangeException(nameof(pin), "The pin belongs to the secure world.");
            }
        }
    }
}
