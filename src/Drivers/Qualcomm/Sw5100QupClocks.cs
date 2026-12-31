using System;

namespace GlieseOS.Drivers.Qualcomm;

/// <summary>
/// The clocks of a serial engine of the SW5100's first QUP wrapper, in the SoC's clock
/// controller (GCC): the wrapper's two bus clocks, without which a register of an engine
/// cannot be read, its two core clocks and the engine's own.
/// <para>
/// They are votes: the processor sets its bit, and the clock runs while anyone votes for it.
/// A vote is never taken back here, so nothing the firmware relies on is turned off.
/// </para>
/// <para>
/// A bus clock can also be gated by the hardware, which then runs it only while the bus is
/// used. The watch's firmware leaves the slave one that way, with every vote already there.
/// </para>
/// </summary>
internal sealed class Sw5100QupClocks
{
    /// <summary>The processor's vote register, and the wrapper's and the engine's bits in it.</summary>
    private const uint Vote = 0x7900C;
    private const uint MasterBusVote = 1u << 6;
    private const uint SlaveBusVote = 1u << 7;
    private const uint CoreVote = 1u << 8;
    private const uint DoubleCoreVote = 1u << 9;
    private const uint FirstEngineVote = 1u << 10;
    private const uint WrapperVotes = MasterBusVote | SlaveBusVote | CoreVote | DoubleCoreVote;

    /// <summary>Each clock's status register: bit 31 reads 1 while the clock is off.</summary>
    private const uint MasterBusStatus = 0x1F004;
    private const uint SlaveBusStatus = 0x1F008;
    private const uint CoreStatus = 0x1F00C;
    private const uint DoubleCoreStatus = 0x1F018;
    private const uint ClockOff = 1u << 31;

    /// <summary>
    /// Set in the status of a bus clock the hardware gates by itself. Such a clock starts with
    /// the access that needs it, so its status reads off at rest and says nothing.
    /// </summary>
    private const uint GatedByHardware = 1u << 1;

    /// <summary>The registers of the first engine's clock, and the distance to the next engine's.</summary>
    private const uint FirstEngine = 0x1F14C;
    private const uint EngineBytes = 0x134;

    /// <summary>The engine's clock's status, then its generator: its command, its configuration, and whether the engine picks its frequency itself.</summary>
    private const uint EngineStatus = 0x00;
    private const uint GeneratorCommand = 0x08;
    private const uint GeneratorConfig = 0x0C;
    private const uint GeneratorLevels = 0x1C;
    private const uint GeneratorUpdate = 1u << 0;
    private const uint LevelsEnabled = 1u << 0;

    /// <summary>The source (bits 10:8), the divider (4:0) and the mode (13:12): all 0 is the 19.2 MHz crystal, undivided.</summary>
    private const uint GeneratorSourceBits = 0x371F;

    /// <summary>The engines whose registers were read in the clock controller's description: the first six.</summary>
    public const uint KnownEngines = 6;

    /// <summary>How long a clock is given to start or a generator to switch, and how often it is asked.</summary>
    private const uint WaitMicroseconds = 5000;
    private const uint StepMicroseconds = 50;

    private readonly IRegisters _registers;
    private readonly IDelay _delay;
    private readonly IDriverLog _log;

    /// <summary>The engine's place among the clock controller's registers, and the votes its bus needs.</summary>
    private readonly uint _engine;
    private readonly uint _votes;

    /// <param name="registers">The clock controller's registers, from its base.</param>
    /// <param name="engine">The engine's number in the wrapper, from 0.</param>
    public Sw5100QupClocks(IRegisters registers, uint engine, IDelay delay, IDriverLog log)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(engine, KnownEngines);
        _registers = registers;
        _engine = FirstEngine + (engine * EngineBytes);
        _votes = WrapperVotes | (FirstEngineVote << (int)engine);
        _delay = delay;
        _log = log;
    }

    /// <summary>
    /// Votes the clocks on and waits for them to run, the engine's on the 19.2 MHz the timing
    /// of an I2C bus is computed from. A UART changes it after (<see cref="Sw5100UartClock"/>).
    /// </summary>
    /// <returns>Null once the engine's registers can be read and its clock runs, else what did not start.</returns>
    public string? Enable()
    {
        _log.Stage("clk: reading the votes");
        uint before = _registers.Read32(Vote);
        _registers.Write32(Vote, before | _votes);
        uint after = _registers.Read32(Vote);
        _log.Stage($"clk: votes {before:X} > {after:X}");

        // A register that does not keep the votes is not the one this was written for:
        // nothing further is touched on its word that the clocks run.
        if ((after & _votes) != _votes)
        {
            return $"clock votes did not take ({after:X})";
        }

        bool runs = BusClockRuns(MasterBusStatus) && BusClockRuns(SlaveBusStatus);
        uint master = _registers.Read32(MasterBusStatus);
        uint slave = _registers.Read32(SlaveBusStatus);
        _log.Stage($"clk: bus {master:X} {slave:X}");
        if (!runs)
        {
            return $"bus clocks off ({master:X} {slave:X})";
        }

        // The processor's vote does not start the core clocks when their source, which the
        // power manager owns, is off. The engine is then deaf, and its registers still read.
        if (!Runs(CoreStatus) || !Runs(DoubleCoreStatus))
        {
            _log.Stage($"clk: core off {_registers.Read32(CoreStatus):X} {_registers.Read32(DoubleCoreStatus):X}");
        }

        uint config = _registers.Read32(_engine + GeneratorConfig);
        uint levels = _registers.Read32(_engine + GeneratorLevels);
        _log.Stage($"clk: generator {config:X}, levels {levels:X}");
        if ((levels & LevelsEnabled) == 0 && (config & GeneratorSourceBits) != 0)
        {
            _registers.Write32(_engine + GeneratorConfig, config & ~GeneratorSourceBits);
            _registers.Write32(_engine + GeneratorCommand, _registers.Read32(_engine + GeneratorCommand) | GeneratorUpdate);
            if (!Settles(_engine + GeneratorCommand, GeneratorUpdate))
            {
                return $"clock generator stuck ({_registers.Read32(_engine + GeneratorCommand):X})";
            }
        }

        if (!Runs(_engine + EngineStatus))
        {
            return $"engine clock off ({_registers.Read32(_engine + EngineStatus):X})";
        }

        return null;
    }

    /// <summary>
    /// Waits for a bus clock's status to say it runs. A clock the hardware gates is not waited
    /// for: voted for, it runs whenever the bus is used, and reads off until then.
    /// </summary>
    private bool BusClockRuns(uint status)
    {
        return (_registers.Read32(status) & GatedByHardware) != 0 || Runs(status);
    }

    /// <summary>Waits for a clock's status to say it runs.</summary>
    private bool Runs(uint status)
    {
        return Settles(status, ClockOff);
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
