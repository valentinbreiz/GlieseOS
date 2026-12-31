using System;

namespace GlieseOS.Drivers.Qualcomm;

/// <summary>
/// The frequency of the clock of a serial engine that is a UART, on the SW5100. An I2C bus
/// runs on the crystal; no speed of a serial line is a whole fraction of it, so the clock
/// comes from the SoC's first PLL, divided by a fraction.
/// <para>
/// The boot firmware can have left the engine a table of eight clocks to pick from by itself:
/// the watch's first two engines have it so. The clock is then one of that table's, and the
/// engine is told its place. Without a table the clock's generator is set here.
/// </para>
/// <para>
/// No clock above 75 MHz is used: past it the SoC's logic needs a higher voltage, which is
/// the power manager's to give and is not asked for.
/// </para>
/// </summary>
internal sealed class Sw5100UartClock
{
    /// <summary>The processor's vote for the first PLL, and that PLL's mode, whose bit 31 reads 1 once it is locked.</summary>
    private const uint PllVote = 0x79000;
    private const uint FirstPllVote = 1u << 0;
    private const uint FirstPllMode = 0x0;
    private const uint PllLocked = 1u << 31;

    /// <summary>The generator of the first engine's clock, and the distance to the next engine's.</summary>
    private const uint FirstGenerator = 0x1F154;
    private const uint EngineBytes = 0x134;

    // The generator's registers.
    private const uint Command = 0x00;
    private const uint Config = 0x04;
    private const uint Multiplier = 0x08;
    private const uint Complement = 0x0C;
    private const uint Duty = 0x10;
    private const uint TableControl = 0x14;
    private const uint TableConfig = 0x1C;
    private const uint TableMultiplier = 0x5C;
    private const uint TableComplement = 0x9C;

    private const uint Update = 1u << 0;
    private const uint TableEnabled = 1u << 0;
    private const uint TableEntries = 8;

    /// <summary>A setting: twice the divider less one in bits 4:0, the source in 10:8, the mode in 13:12, where 2 multiplies by a fraction.</summary>
    private const uint DividerMask = 0x1F;
    private const int SourceShift = 8;
    private const uint SourceMask = 0x7;
    private const uint ModeMask = 0x3000;
    private const uint FractionMode = 0x2000;
    private const uint ConfigMask = DividerMask | (SourceMask << SourceShift) | ModeMask;
    private const uint FractionMask = 0xFFFF;

    /// <summary>The sources a setting can name whose frequency is known: the crystal, the first PLL and its half.</summary>
    private const uint Crystal = 0;
    private const uint FirstPll = 1;
    private const uint FirstPllHalf = 2;
    private const ulong CrystalHertz = 19200000;
    private const ulong FirstPllHertz = 600000000;
    private const ulong FirstPllHalfHertz = 300000000;

    private const uint FastestHertz = 75000000;

    /// <summary>How far a line's speed can be from the one asked for: one part in a hundred.</summary>
    private const uint Tolerance = 100;

    /// <summary>The longest divider the engine takes.</summary>
    private const uint LongestDivider = 0xFFF;

    private const uint WaitMicroseconds = 5000;
    private const uint StepMicroseconds = 50;

    /// <summary>What the SoC's own description makes of the PLL's half for these engines, up to 75 MHz: a setting, its fraction.</summary>
    private static readonly Setting[] s_usual =
    [
        new(FractionMode | (FirstPllHalf << SourceShift) | 1, 384, 15625),
        new(FractionMode | (FirstPllHalf << SourceShift) | 1, 768, 15625),
        new(0, 0, 0),
        new(FractionMode | (FirstPllHalf << SourceShift) | 1, 1536, 15625),
        new(FractionMode | (FirstPllHalf << SourceShift) | 1, 8, 75),
        new(FractionMode | (FirstPllHalf << SourceShift) | 1, 4, 25),
        new(FractionMode | (FirstPllHalf << SourceShift) | 1, 16, 75),
        new((FirstPllHalf << SourceShift) | 7, 0, 0),
    ];

    private readonly IRegisters _registers;
    private readonly IDelay _delay;
    private readonly IDriverLog _log;
    private readonly uint _generator;

    private Setting[] _settings = [];

    /// <param name="registers">The clock controller's registers, from its base.</param>
    /// <param name="engine">The engine's number in the wrapper, from 0.</param>
    public Sw5100UartClock(IRegisters registers, uint engine, IDelay delay, IDriverLog log)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(engine, Sw5100QupClocks.KnownEngines);
        _registers = registers;
        _generator = FirstGenerator + (engine * EngineBytes);
        _delay = delay;
        _log = log;
    }

    /// <summary>Whether the engine picks its clock from a table by itself, by the place it is told.</summary>
    public bool PickedByEngine { get; private set; }

    /// <summary>Turns the PLL on and reads which clocks the engine can have.</summary>
    /// <returns>Null when there are some, else what did not start.</returns>
    public string? Start()
    {
        _log.Stage("clk: reading the PLL");
        uint before = _registers.Read32(PllVote);
        uint mode = _registers.Read32(FirstPllMode);
        _registers.Write32(PllVote, before | FirstPllVote);
        uint after = _registers.Read32(PllVote);
        _log.Stage($"clk: PLL votes {before:X} > {after:X}, mode {mode:X}");
        if ((after & FirstPllVote) == 0)
        {
            return $"PLL vote did not take ({after:X})";
        }

        if (!Reads(FirstPllMode, PllLocked, PllLocked))
        {
            return $"PLL not locked ({_registers.Read32(FirstPllMode):X})";
        }

        uint control = _registers.Read32(_generator + TableControl);
        PickedByEngine = (control & TableEnabled) != 0;
        if (!PickedByEngine)
        {
            _settings = s_usual;
            _log.Stage($"clk: no table ({control:X}), set here");
            return null;
        }

        _settings = new Setting[TableEntries];
        for (uint i = 0; i < TableEntries; i++)
        {
            uint config = _registers.Read32(_generator + TableConfig + (4 * i));
            uint multiplier = 0;
            uint divisor = 0;
            if ((config & ModeMask) != 0)
            {
                // The register holds the complement of the divisor less the multiplier.
                multiplier = _registers.Read32(_generator + TableMultiplier + (4 * i)) & FractionMask;
                divisor = (~_registers.Read32(_generator + TableComplement + (4 * i)) & FractionMask) + multiplier;
            }

            _settings[i] = new Setting(config, multiplier, divisor);
        }

        _log.Stage($"clk: table kHz {Kilohertz(0)} {Kilohertz(1)} {Kilohertz(2)} {Kilohertz(3)}");
        _log.Stage($"clk: and {Kilohertz(4)} {Kilohertz(5)} {Kilohertz(6)} {Kilohertz(7)}");
        return null;
    }

    /// <summary>
    /// The way to a speed that is the nearest to it, the slowest clock first among equals.
    /// </summary>
    /// <param name="bitsPerSecond">The line's speed.</param>
    /// <param name="samples">How many times the engine looks at the line for a bit.</param>
    /// <returns>Null when no clock gets to within one part in a hundred.</returns>
    public UartRate? Find(uint bitsPerSecond, uint samples)
    {
        ulong wanted = (ulong)bitsPerSecond * samples;
        UartRate? best = null;
        ulong bestError = ulong.MaxValue;
        for (uint i = 0; i < _settings.Length; i++)
        {
            ulong hertz = _settings[i].Hertz;
            ulong divider = (hertz + (wanted / 2)) / wanted;
            if (hertz > FastestHertz || divider == 0 || divider > LongestDivider)
            {
                continue;
            }

            // Compared over the same divider, so that nothing is rounded away.
            ulong got = hertz * 1000 / divider;
            ulong error = got > wanted * 1000 ? got - (wanted * 1000) : (wanted * 1000) - got;
            if (error * Tolerance > wanted * 1000)
            {
                continue;
            }

            if (error < bestError || (error == bestError && hertz < best!.Value.Hertz))
            {
                bestError = error;
                best = new UartRate(i, (uint)hertz, (uint)divider);
            }
        }

        return best;
    }

    /// <summary>Has the engine's clock run at a frequency, when the engine does not pick it itself.</summary>
    /// <returns>Null when it does, else what did not take.</returns>
    public string? Use(UartRate rate)
    {
        if (PickedByEngine)
        {
            return null;
        }

        Setting setting = _settings[rate.Place];
        if (setting.Divisor != 0)
        {
            // Half of the time high, as near as the fraction allows.
            uint duty = Math.Clamp(setting.Divisor, setting.Multiplier, 2 * (setting.Divisor - setting.Multiplier));
            Change(Multiplier, FractionMask, setting.Multiplier);
            Change(Complement, FractionMask, ~(setting.Divisor - setting.Multiplier) & FractionMask);
            Change(Duty, FractionMask, ~duty & FractionMask);
        }

        Change(Config, ConfigMask, setting.Config);
        _registers.Write32(_generator + Command, _registers.Read32(_generator + Command) | Update);
        return Reads(_generator + Command, Update, 0) ? null : $"clock generator stuck ({_registers.Read32(_generator + Command):X})";
    }

    private void Change(uint register, uint mask, uint value)
    {
        _registers.Write32(_generator + register, (_registers.Read32(_generator + register) & ~mask) | value);
    }

    private bool Reads(uint register, uint bits, uint value)
    {
        for (uint waited = 0; waited <= WaitMicroseconds; waited += StepMicroseconds)
        {
            if ((_registers.Read32(register) & bits) == value)
            {
                return true;
            }

            _delay.Wait(StepMicroseconds);
        }

        return false;
    }

    private ulong Kilohertz(int place)
    {
        return (_settings[place].Hertz + 500) / 1000;
    }

    /// <summary>A setting of the generator, and the fraction it multiplies by when it does.</summary>
    private readonly record struct Setting(uint Config, uint Multiplier, uint Divisor)
    {
        /// <summary>The frequency it gives; 0 for a source whose frequency is not known.</summary>
        public ulong Hertz
        {
            get
            {
                ulong hertz = ((Config >> SourceShift) & SourceMask) switch
                {
                    Crystal => CrystalHertz,
                    FirstPll => FirstPllHertz,
                    FirstPllHalf => FirstPllHalfHertz,
                    _ => 0,
                };
                uint divider = Config & DividerMask;
                if (divider != 0)
                {
                    hertz = hertz * 2 / (divider + 1);
                }

                if ((Config & ModeMask) == 0)
                {
                    return hertz;
                }

                return Divisor == 0 ? 0 : hertz * Multiplier / Divisor;
            }
        }
    }
}
