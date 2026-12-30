namespace GlieseOS.Drivers.Bench.Models;

/// <summary>
/// A model of the part of the SW5100's clock controller the second SD controller needs: its
/// reset, its two clocks and the generator of its core clock. A clock runs when it is turned
/// on, unless the bench says it never starts. The generator takes a new setting only while it
/// is on, which it is when forced or while the core clock is.
/// </summary>
internal sealed class SdccClockModel : IRegisters
{
    private const uint BlockReset = 0x1E000;
    private const uint CoreClock = 0x1E004;
    private const uint BusClock = 0x1E00C;
    private const uint GeneratorCommand = 0x1E010;
    private const uint GeneratorConfig = 0x1E014;
    private const uint GeneratorM = 0x1E018;
    private const uint GeneratorN = 0x1E01C;
    private const uint GeneratorD = 0x1E020;

    private const uint HeldInReset = 1u << 0;
    private const uint ClockEnable = 1u << 0;
    private const uint GatedByHardware = 1u << 1;
    private const uint ClockOff = 1u << 31;
    private const uint GeneratorUpdate = 1u << 0;
    private const uint GeneratorForcedOn = 1u << 1;
    private const uint GeneratorOff = 1u << 31;

    private const uint DividerBits = 0x1F;
    private const int SourceShift = 8;
    private const uint SourceBits = 0x7;
    private const int ModeShift = 12;
    private const uint ModeBits = 0x3;
    private const uint FractionMode = 2;
    private const uint FractionBits = 0xFF;

    /// <summary>The crystal's frequency, and the one the model gives a generator on any other source.</summary>
    private const uint CrystalHertz = 19200000;
    private const uint OtherSourceHertz = 100000000;

    private readonly BenchLedger _ledger;

    private uint _appliedConfig;
    private uint _appliedM;
    private uint _appliedN;
    private bool _updatePending;
    private bool _heldByDriver;

    public SdccClockModel(BenchLedger ledger)
    {
        _ledger = ledger;
    }

    /// <summary>The registers as they stand, to set them as the firmware could leave them and to read what a driver made of them.</summary>
    public uint ResetValue { get; set; }

    public uint BusValue { get; set; }

    public uint CoreValue { get; set; }

    public uint CommandValue { get; private set; }

    public uint ConfigValue { get; set; }

    public uint MValue { get; set; }

    public uint NValue { get; set; }

    public uint DValue { get; set; }

    /// <summary>A bus clock the firmware left for the hardware to gate: it reads off at rest and runs when the controller is used.</summary>
    public bool BusClockGatedByHardware { get; set; }

    /// <summary>Registers that keep nothing of what is written to them.</summary>
    public bool IgnoresWrites { get; set; }

    /// <summary>Clocks that stay off whatever is asked, and a generator that never comes on or never takes a new setting.</summary>
    public bool BusClockNeverStarts { get; set; }

    public bool CoreClockNeverStarts { get; set; }

    public bool GeneratorStaysOff { get; set; }

    public bool GeneratorNeverSettles { get; set; }

    /// <summary>
    /// How many times a driver held the controller in reset and let it go. A reset the
    /// firmware left held, which a driver only lets go of, is not one of them.
    /// </summary>
    public int BlockResets { get; private set; }

    /// <summary>Whether a register of the SD controller can be read.</summary>
    public bool BusClockRuns => !BusClockNeverStarts && (BusValue & ClockEnable) != 0 && (ResetValue & HeldInReset) == 0;

    /// <summary>How many times the generator took a setting other than the one it had: the core clock changed speed.</summary>
    public int SettingChanges { get; private set; }

    /// <summary>Whether the generator is kept on by force, which a driver lets go of once the core clock keeps it on.</summary>
    public bool GeneratorForced => (CommandValue & GeneratorForcedOn) != 0;

    /// <summary>Whether the controller has the clock it works with and gives the card.</summary>
    public bool CoreClockRuns => !CoreClockNeverStarts && (CoreValue & ClockEnable) != 0 && (ResetValue & HeldInReset) == 0;

    /// <summary>The frequency of the core clock, from the setting the generator last took.</summary>
    public uint CoreHertz
    {
        get
        {
            if (((_appliedConfig >> SourceShift) & SourceBits) != 0)
            {
                return OtherSourceHertz;
            }

            // A divider written as d divides by (d + 1) / 2, 0 not at all, and a fraction keeps
            // m pulses of n.
            uint divider = _appliedConfig & DividerBits;
            ulong hertz = divider == 0 ? CrystalHertz : CrystalHertz * 2UL / (divider + 1);
            if (((_appliedConfig >> ModeShift) & ModeBits) == FractionMode)
            {
                uint m = _appliedM & FractionBits;
                uint n = (~_appliedN & FractionBits) + m;
                hertz = n == 0 ? 0 : hertz * m / n;
            }

            return (uint)hertz;
        }
    }

    private bool GeneratorOn => !GeneratorStaysOff && ((CommandValue & GeneratorForcedOn) != 0 || (CoreValue & ClockEnable) != 0);

    /// <inheritdoc/>
    public uint Read32(uint offset)
    {
        switch (offset)
        {
            case BlockReset:
                return ResetValue;
            case BusClock:
                return BusClockGatedByHardware ? BusValue | GatedByHardware | ClockOff : BusValue | (BusClockRuns ? 0 : ClockOff);
            case CoreClock:
                return CoreValue | (CoreClockRuns ? 0 : ClockOff);
            case GeneratorCommand:
                return CommandValue | (_updatePending ? GeneratorUpdate : 0) | (GeneratorOn ? 0 : GeneratorOff);
            case GeneratorConfig:
                return ConfigValue;
            case GeneratorM:
                return MValue;
            case GeneratorN:
                return NValue;
            case GeneratorD:
                return DValue;
            default:
                _ledger.Violation($"clock controller: read of 0x{offset:X}, which the bench has no model of");
                return 0;
        }
    }

    /// <inheritdoc/>
    public void Write32(uint offset, uint value)
    {
        if (IgnoresWrites)
        {
            return;
        }

        switch (offset)
        {
            case BlockReset:
                if ((value & HeldInReset) != 0 && (ResetValue & HeldInReset) == 0)
                {
                    _heldByDriver = true;
                }
                else if ((value & HeldInReset) == 0 && (ResetValue & HeldInReset) != 0 && _heldByDriver)
                {
                    _heldByDriver = false;
                    BlockResets++;
                }

                ResetValue = value;
                break;
            case BusClock:
                if ((BusValue & ~value & ClockEnable) != 0)
                {
                    _ledger.Violation("clock controller: the sd bus clock turned off");
                }

                BusValue = value & ~ClockOff;
                break;
            case CoreClock:
                if ((CoreValue & ~value & ClockEnable) != 0)
                {
                    _ledger.Violation("clock controller: the sd core clock turned off");
                }

                CoreValue = value & ~ClockOff;
                Apply();
                break;
            case GeneratorCommand:
                CommandValue = value & GeneratorForcedOn;
                _updatePending |= (value & GeneratorUpdate) != 0;
                Apply();
                break;
            case GeneratorConfig:
                ConfigValue = value;
                break;
            case GeneratorM:
                MValue = value;
                break;
            case GeneratorN:
                NValue = value;
                break;
            case GeneratorD:
                DValue = value;
                break;
            default:
                _ledger.Violation($"clock controller: write of 0x{value:X} to 0x{offset:X}, which the bench has no model of");
                break;
        }
    }

    /// <summary>The generator takes the setting it was told to, when it is on.</summary>
    private void Apply()
    {
        if (!_updatePending || !GeneratorOn || GeneratorNeverSettles)
        {
            return;
        }

        if (_appliedConfig != ConfigValue || _appliedM != MValue || _appliedN != NValue)
        {
            SettingChanges++;
        }

        _appliedConfig = ConfigValue;
        _appliedM = MValue;
        _appliedN = NValue;
        _updatePending = false;
    }
}
