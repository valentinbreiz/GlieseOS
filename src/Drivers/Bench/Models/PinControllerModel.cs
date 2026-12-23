namespace GlieseOS.Drivers.Bench;

/// <summary>
/// A model of the SW5100's pin controller: one control register a pin, of which the function
/// and the pull are what the bench looks at. A pin of the secure world is not to be touched.
/// </summary>
internal sealed class PinControllerModel : IRegisters
{
    private const uint PinStride = 0x1000;
    private const uint PinCount = 16;
    private const uint PullMask = 0x3;
    private const int FunctionShift = 2;
    private const uint FunctionMask = 0xF;
    private const uint PullUp = 3;

    /// <summary>What a pin nobody set up reads: a plain input, pulled down.</summary>
    private const uint AtReset = 0x1;

    private static readonly uint[] s_reserved = [0, 1, 2, 3, 9];

    private readonly BenchLedger _ledger;
    private readonly uint[] _controls = new uint[PinCount];

    public PinControllerModel(BenchLedger ledger)
    {
        _ledger = ledger;
        for (int i = 0; i < _controls.Length; i++)
        {
            _controls[i] = AtReset;
        }
    }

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

    /// <inheritdoc/>
    public uint Read32(uint offset)
    {
        return Find(offset, out uint pin) ? _controls[pin] : 0;
    }

    /// <inheritdoc/>
    public void Write32(uint offset, uint value)
    {
        if (Find(offset, out uint pin))
        {
            _controls[pin] = value;
        }
    }

    private bool Find(uint offset, out uint pin)
    {
        pin = offset / PinStride;
        if (offset % PinStride != 0 || pin >= PinCount)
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
