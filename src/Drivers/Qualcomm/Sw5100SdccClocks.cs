namespace GlieseOS.Drivers.Qualcomm;

/// <summary>
/// The clocks of the SW5100's second SD controller, the one the watch's WiFi chip is on, in
/// the SoC's clock controller (GCC): its bus clock, without which none of its registers can
/// be read, and its core clock, which is also the clock it gives the card.
/// <para>
/// Unlike a serial engine's, they are plain enables of the processor's own, and the core
/// clock has a generator the processor sets: here to 400 kHz, the speed a card is found at,
/// from the 19.2 MHz crystal, which always runs, and then to the crystal's own 19.2 MHz,
/// which a card that was found takes without being told.
/// </para>
/// </summary>
internal sealed class Sw5100SdccClocks
{
    /// <summary>The controller's reset: bit 0 set holds the whole block in reset.</summary>
    private const uint BlockReset = 0x1E000;
    private const uint HeldInReset = 1u << 0;

    /// <summary>How long the block is held in reset, and how long it is then given: what the watch's own kernel gives a controller it resets.</summary>
    private const uint ResetMicroseconds = 200;

    /// <summary>The two clocks: bit 0 turns one on, bit 31 reads 1 while it is off.</summary>
    private const uint CoreClock = 0x1E004;
    private const uint BusClock = 0x1E00C;
    private const uint ClockEnable = 1u << 0;
    private const uint ClockOff = 1u << 31;

    /// <summary>
    /// Set in the status of a bus clock the hardware gates by itself. Such a clock starts with
    /// the access that needs it, so its status reads off at rest and says nothing.
    /// </summary>
    private const uint GatedByHardware = 1u << 1;

    /// <summary>The core clock's generator: its command, its setting and its fraction.</summary>
    private const uint GeneratorCommand = 0x1E010;
    private const uint GeneratorConfig = 0x1E014;
    private const uint GeneratorM = 0x1E018;
    private const uint GeneratorN = 0x1E01C;
    private const uint GeneratorD = 0x1E020;

    /// <summary>The command's bits: take the new setting, keep the generator on, and whether it is off.</summary>
    private const uint GeneratorUpdate = 1u << 0;
    private const uint GeneratorForcedOn = 1u << 1;
    private const uint GeneratorOff = 1u << 31;

    /// <summary>The bits of a setting: the divider (4:0), the source (10:8), the mode (13:12) and the hardware's control (20).</summary>
    private const uint SettingBits = 0x10371F;

    /// <summary>The fraction's registers are 8 bits wide.</summary>
    private const uint FractionBits = 0xFF;

    /// <summary>
    /// 400 kHz: the crystal (source 0) divided by 12 (a divider of n is written 2n - 1), then
    /// one pulse kept of four, which the mode turns on. The fraction 1 of 4 is written as 1,
    /// the complement of 4 - 1 and the complement of 4.
    /// </summary>
    private const uint SlowSetting = 0x2017;
    private const uint SlowM = 0x01;
    private const uint SlowN = 0xFC;
    private const uint SlowD = 0xFB;

    /// <summary>The speed that setting gives.</summary>
    public const uint SlowHertz = 400000;

    /// <summary>19.2 MHz: the crystal divided by 1, written 2 x 1 - 1, with no fraction.</summary>
    private const uint FastSetting = 0x0001;

    /// <summary>The speed that setting gives: under the 25 MHz every card takes once found.</summary>
    public const uint FastHertz = 19200000;

    /// <summary>How long a clock is given to start or the generator to switch, and how often it is asked.</summary>
    private const uint WaitMicroseconds = 5000;
    private const uint StepMicroseconds = 50;

    private readonly IRegisters _registers;
    private readonly IDelay _delay;
    private readonly IDriverLog _log;

    /// <param name="registers">The clock controller's registers, from its base.</param>
    public Sw5100SdccClocks(IRegisters registers, IDelay delay, IDriverLog log)
    {
        _registers = registers;
        _delay = delay;
        _log = log;
    }

    /// <summary>The speed the core clock was last set to, 0 before <see cref="Enable"/>.</summary>
    public uint Hertz { get; private set; }

    /// <summary>Turns the two clocks on, the core clock at 400 kHz, and waits for them to run.</summary>
    /// <returns>Null once the controller's registers can be read and it has its clock, else what did not start.</returns>
    public string? Enable()
    {
        _log.Stage("sdcc: reading the clocks");
        uint reset = _registers.Read32(BlockReset);
        uint bus = _registers.Read32(BusClock);
        uint core = _registers.Read32(CoreClock);
        uint setting = _registers.Read32(GeneratorConfig);
        _log.Stage($"sdcc: was {reset:X} {setting:X}");
        _log.Stage($"sdcc: clk {bus:X} {core:X}");

        // A controller held in reset answers nothing. The watch's own kernel never looks at
        // this bit, so it is expected clear; it is only let go of when it is found set.
        if ((reset & HeldInReset) != 0)
        {
            _registers.Write32(BlockReset, reset & ~HeldInReset);
        }

        // A register that does not keep the enable is not the one this was written for:
        // nothing further is touched on its word that the clocks run.
        _registers.Write32(BusClock, bus | ClockEnable);
        uint kept = _registers.Read32(BusClock);
        if ((kept & ClockEnable) == 0)
        {
            return $"sd clock enable did not take ({kept:X})";
        }

        // The watch's own kernel waits for this clock to read on. One the firmware left for
        // the hardware to gate is not waited for, as on the touchscreen's bus.
        if ((kept & GatedByHardware) == 0 && !Settles(BusClock, ClockOff))
        {
            return $"sd bus clock off ({_registers.Read32(BusClock):X})";
        }

        // The watch's own kernel keeps the generator on by force while it changes its
        // setting, and so does this; the core clock then keeps it on, and is turned on before
        // the force is let go.
        if (!Configure(fast: false))
        {
            return $"sd clock generator stuck ({_registers.Read32(GeneratorCommand):X})";
        }

        _registers.Write32(CoreClock, _registers.Read32(CoreClock) | ClockEnable);
        bool runs = Settles(CoreClock, ClockOff);
        _registers.Write32(GeneratorCommand, _registers.Read32(GeneratorCommand) & ~GeneratorForcedOn);
        if (!runs)
        {
            return $"sd core clock off ({_registers.Read32(CoreClock):X})";
        }

        Hertz = SlowHertz;
        _log.Stage($"sdcc: now {_registers.Read32(BusClock):X} {_registers.Read32(CoreClock):X} {_registers.Read32(GeneratorConfig):X}");
        return null;
    }

    /// <summary>
    /// Holds the whole controller in reset for a moment and lets it go, its clocks left on:
    /// every register of the controller is then as at power-on, and none is to be touched
    /// while the reset is held. The watch's own kernel does this at the start of a controller
    /// whose tree names a reset; the watch's tree names none for this one, so that kernel
    /// never does it here. It is what is left to try on a card that is not found otherwise.
    /// </summary>
    public void ResetBlock()
    {
        uint value = _registers.Read32(BlockReset);
        _registers.Write32(BlockReset, value | HeldInReset);
        _delay.Wait(ResetMicroseconds);
        _registers.Write32(BlockReset, value & ~HeldInReset);
        _delay.Wait(ResetMicroseconds);
        _log.Stage($"sdcc: block reset, {_registers.Read32(BlockReset):X}");
    }

    /// <summary>Says whether the two clocks and the generator read as running: their registers, for a log.</summary>
    public void Report()
    {
        _log.Stage($"sdcc: runs {_registers.Read32(BusClock):X} {_registers.Read32(CoreClock):X} {_registers.Read32(GeneratorCommand):X}");
    }

    /// <summary>
    /// Sets the core clock to one of its two speeds, the clocks being on. The generator
    /// changes its setting without a pulse cut short, so the controller keeps its clock
    /// through it.
    /// </summary>
    /// <param name="fast">19.2 MHz, else 400 kHz.</param>
    /// <returns>Null once the generator took the setting, else what did not pass.</returns>
    public string? SetSpeed(bool fast)
    {
        _log.Stage(fast ? "sdcc: to 19.2 MHz" : "sdcc: to 400 kHz");
        bool taken = Configure(fast);
        _registers.Write32(GeneratorCommand, _registers.Read32(GeneratorCommand) & ~GeneratorForcedOn);
        if (!taken)
        {
            return $"sd clock generator stuck ({_registers.Read32(GeneratorCommand):X})";
        }

        Hertz = fast ? FastHertz : SlowHertz;
        return null;
    }

    /// <summary>
    /// Gives the generator a setting, keeping it on by force meanwhile; the force is left on
    /// for the caller to let go. A generator that stays off is said, and the setting is still
    /// written: the crystal it asks for always runs.
    /// </summary>
    /// <returns>False when the generator never took the setting.</returns>
    private bool Configure(bool fast)
    {
        uint command = _registers.Read32(GeneratorCommand);
        _registers.Write32(GeneratorCommand, command | GeneratorForcedOn);
        if (!Settles(GeneratorCommand, GeneratorOff))
        {
            _log.Stage($"sdcc: generator off {_registers.Read32(GeneratorCommand):X}");
        }

        // The fraction is written only for a setting that has one, as the watch's own kernel
        // writes it: the setting's mode is what turns it on.
        if (!fast)
        {
            _registers.Write32(GeneratorM, (_registers.Read32(GeneratorM) & ~FractionBits) | SlowM);
            _registers.Write32(GeneratorN, (_registers.Read32(GeneratorN) & ~FractionBits) | SlowN);
            _registers.Write32(GeneratorD, (_registers.Read32(GeneratorD) & ~FractionBits) | SlowD);
        }

        uint setting = fast ? FastSetting : SlowSetting;
        _registers.Write32(GeneratorConfig, (_registers.Read32(GeneratorConfig) & ~SettingBits) | setting);
        _registers.Write32(GeneratorCommand, _registers.Read32(GeneratorCommand) | GeneratorUpdate);
        return Settles(GeneratorCommand, GeneratorUpdate);
    }

    /// <summary>Waits for <paramref name="bits"/> of a register to read 0.</summary>
    private bool Settles(uint register, uint bits)
    {
        for (uint waited = 0; waited <= WaitMicroseconds; waited += StepMicroseconds)
        {
            if ((_registers.Read32(register) & bits) == 0)
            {
                return true;
            }

            _delay.Wait(StepMicroseconds);
        }

        return false;
    }
}
