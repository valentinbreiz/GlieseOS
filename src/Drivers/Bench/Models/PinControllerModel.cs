using System;

namespace GlieseOS.Drivers.Bench.Models;

/// <summary>
/// A model of the SW5100's pin controller: a control register a pin, of which the function,
/// the pull and the drive are what the bench looks at, and the level register after it. A
/// pin of the secure world is not to be touched.
/// </summary>
internal sealed class PinControllerModel : IRegisters
{
    /// <summary>The pins the bench of the touch bus has: the first sixteen, which hold the bus's two.</summary>
    public const uint TouchPinCount = 16;

    /// <summary>The pins the SoC has.</summary>
    public const uint SocPinCount = 112;

    private const uint PinStride = 0x1000;
    private const uint LevelRegister = 0x4;
    private const uint PullMask = 0x3;
    private const int FunctionShift = 2;
    private const uint FunctionMask = 0xF;
    private const int DriveShift = 6;
    private const uint DriveMask = 0x7;
    private const uint OutputEnable = 1u << 9;
    private const uint PullUp = 3;
    private const uint LevelRead = 1u << 0;
    private const uint LevelDriven = 1u << 1;

    /// <summary>What a pin nobody set up reads: a plain input, pulled down.</summary>
    private const uint AtReset = 0x1;

    private static readonly uint[] s_reserved = [0, 1, 2, 3, 9, 111];

    private readonly BenchLedger _ledger;
    private readonly uint[] _controls;
    private readonly uint[] _levels;
    private readonly bool[] _inputs;
    private readonly bool[] _halves;

    /// <param name="pinCount">How many pins the model has, from pin 0: an access past them is one the bench has no model of.</param>
    public PinControllerModel(BenchLedger ledger, uint pinCount = TouchPinCount)
    {
        _ledger = ledger;
        _controls = new uint[pinCount];
        _levels = new uint[pinCount];
        _inputs = new bool[pinCount];
        _halves = new bool[pinCount];
        for (int i = 0; i < _controls.Length; i++)
        {
            _controls[i] = AtReset;
        }
    }

    /// <summary>Called with a pin's number after one of its registers was written.</summary>
    public Action<uint>? Changed { get; set; }

    /// <summary>
    /// Asked with a pin's number whether its line carries a clock just now. Such a line reads
    /// high one time in two, which is what reads that do not keep step with a clock find.
    /// </summary>
    public Func<uint, bool>? Moves { get; set; }

    /// <summary>A pin's control register, to set a pin up as the firmware could have left it, and to read what a driver made of it.</summary>
    public uint this[uint pin]
    {
        get => _controls[pin];
        set => _controls[pin] = value;
    }

    /// <summary>Whether a pin is given to one of its functions and pulled up, as a line of an I2C bus is.</summary>
    public bool IsBusLine(uint pin, uint function)
    {
        uint control = _controls[pin];
        return ((control >> FunctionShift) & FunctionMask) == function && (control & PullMask) == PullUp;
    }

    /// <summary>Whether a pin is given to one of its functions, with no thought for its pull.</summary>
    public bool HasFunction(uint pin, uint function)
    {
        return ((_controls[pin] >> FunctionShift) & FunctionMask) == function;
    }

    /// <summary>The strength a pin is driven with, in milliamperes.</summary>
    public uint Milliamperes(uint pin)
    {
        return (((_controls[pin] >> DriveShift) & DriveMask) + 1) * 2;
    }

    /// <summary>Whether a pin is a plain output that drives its line high.</summary>
    public bool DrivesHigh(uint pin)
    {
        return IsOutput(pin) && (_levels[pin] & LevelDriven) != 0;
    }

    /// <summary>Whether a pin is a plain output.</summary>
    public bool IsOutput(uint pin)
    {
        return (_controls[pin] & OutputEnable) != 0 && HasFunction(pin, 0);
    }

    /// <summary>What the line of a pin that is an input reads.</summary>
    public void SetInput(uint pin, bool high)
    {
        _inputs[pin] = high;
    }

    /// <summary>The level a pin is set to drive, whether it drives or not: what a firmware could leave.</summary>
    public void SetDriven(uint pin, bool high)
    {
        _levels[pin] = high ? LevelDriven : 0;
    }

    /// <inheritdoc/>
    public uint Read32(uint offset)
    {
        if (!Find(offset, out uint pin, out bool level))
        {
            return 0;
        }

        if (!level)
        {
            return _controls[pin];
        }

        bool high = IsOutput(pin) ? (_levels[pin] & LevelDriven) != 0 : _inputs[pin];
        if (!IsOutput(pin) && Moves is not null && Moves(pin))
        {
            _halves[pin] = !_halves[pin];
            high = _halves[pin];
        }

        return (_levels[pin] & LevelDriven) | (high ? LevelRead : 0);
    }

    /// <inheritdoc/>
    public void Write32(uint offset, uint value)
    {
        if (!Find(offset, out uint pin, out bool level))
        {
            return;
        }

        if (level)
        {
            _levels[pin] = value & LevelDriven;
        }
        else
        {
            _controls[pin] = value;
        }

        Changed?.Invoke(pin);
    }

    private bool Find(uint offset, out uint pin, out bool level)
    {
        pin = offset / PinStride;
        uint register = offset % PinStride;
        level = register == LevelRegister;
        if ((register != 0 && !level) || pin >= (uint)_controls.Length)
        {
            _ledger.Violation($"pin controller: access at 0x{offset:X}, which the bench has no model of");
            return false;
        }

        for (int i = 0; i < s_reserved.Length; i++)
        {
            if (s_reserved[i] == pin)
            {
                _ledger.Violation($"pin controller: pin {pin} belongs to the secure world");
                return false;
            }
        }

        return true;
    }
}
