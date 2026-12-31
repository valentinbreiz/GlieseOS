namespace GlieseOS.Drivers.Bench.Models;

/// <summary>
/// A model of the part of the SW5100's clock controller an I2C bus needs: the processor's
/// vote register, the status of the five clocks it votes for and the clock generator of
/// the bus's serial engine, 1 unless told otherwise. A clock runs when it is voted for, unless the bench says it never starts.
/// A bus clock the bench says the hardware gates reads what a watch's did at rest, off and
/// gated, and still runs for an access once it is voted for.
/// </summary>
internal sealed class ClockControllerModel : IRegisters
{
    private const uint Vote = 0x7900C;
    private const uint MasterBusVote = 1u << 6;
    private const uint SlaveBusVote = 1u << 7;
    private const uint CoreVote = 1u << 8;
    private const uint DoubleCoreVote = 1u << 9;
    private const uint FirstEngineVote = 1u << 10;

    private const uint MasterBusStatus = 0x1F004;
    private const uint SlaveBusStatus = 0x1F008;
    private const uint CoreStatus = 0x1F00C;
    private const uint DoubleCoreStatus = 0x1F018;
    private const uint FirstEngine = 0x1F14C;
    private const uint EngineBytes = 0x134;
    private const uint EngineStatus = 0x00;
    private const uint ClockOff = 1u << 31;

    /// <summary>What the status of the watch's slave bus clock read, voted for and at rest: off, gated by the hardware.</summary>
    private const uint GatedAtRest = 0x8000000A;

    private const uint GeneratorCommand = 0x08;
    private const uint GeneratorConfig = 0x0C;
    private const uint GeneratorLevels = 0x1C;
    private const uint GeneratorUpdate = 1u << 0;
    private const uint SourceBits = 0x371F;

    /// <summary>The crystal's frequency, and the one the model gives a generator set to anything else.</summary>
    private const uint CrystalHertz = 19200000;
    private const uint OtherSourceHertz = 100000000;

    private readonly BenchLedger _ledger;

    private readonly uint _engine;
    private readonly uint _engineVote;

    private uint _appliedConfig;

    /// <param name="vote">What the vote register holds when the kernel starts.</param>
    /// <param name="generatorConfig">What the engine's generator is set to then: 0 is the crystal.</param>
    /// <param name="engine">The number of the serial engine.</param>
    public ClockControllerModel(BenchLedger ledger, uint vote, uint generatorConfig, uint engine = 1)
    {
        _ledger = ledger;
        _engine = FirstEngine + (engine * EngineBytes);
        _engineVote = FirstEngineVote << (int)engine;
        VoteValue = vote;
        ConfigValue = generatorConfig;
        _appliedConfig = generatorConfig;
    }

    public uint VoteValue { get; private set; }

    public uint ConfigValue { get; private set; }

    /// <summary>What the generator's levels register reads: bit 0 set when the engine picks its frequency itself.</summary>
    public uint LevelsValue { get; set; }

    /// <summary>A vote register that keeps nothing of what is written to it.</summary>
    public bool IgnoresVotes { get; set; }

    /// <summary>Bus clocks the hardware gates by itself.</summary>
    public bool MasterBusGated { get; set; }

    public bool SlaveBusGated { get; set; }

    /// <summary>Clocks that stay off whatever is voted, and a generator that never takes a new setting.</summary>
    public bool BusClocksNeverStart { get; set; }

    public bool CoreClocksNeverStart { get; set; }

    public bool EngineClockNeverStarts { get; set; }

    public bool GeneratorNeverSettles { get; set; }

    /// <summary>Whether a register of the wrapper's engines can be read.</summary>
    public bool BusClocksRun => !BusClocksNeverStart && (VoteValue & MasterBusVote) != 0 && (VoteValue & SlaveBusVote) != 0;

    /// <summary>Whether the engine can run a command.</summary>
    public bool EngineRuns => !EngineClockNeverStarts && !CoreClocksNeverStart
        && (VoteValue & _engineVote) != 0 && (VoteValue & CoreVote) != 0 && (VoteValue & DoubleCoreVote) != 0;

    /// <summary>The frequency the engine's clock runs at.</summary>
    public uint EngineHertz => (LevelsValue & 1) != 0 || (_appliedConfig & SourceBits) == 0 ? CrystalHertz : OtherSourceHertz;

    /// <inheritdoc/>
    public uint Read32(uint offset)
    {
        switch (offset)
        {
            case Vote:
                return VoteValue;
            case MasterBusStatus:
                return MasterBusGated ? GatedAtRest : Status(!BusClocksNeverStart && (VoteValue & MasterBusVote) != 0);
            case SlaveBusStatus:
                return SlaveBusGated ? GatedAtRest : Status(!BusClocksNeverStart && (VoteValue & SlaveBusVote) != 0);
            case CoreStatus:
                return Status(!CoreClocksNeverStart && (VoteValue & CoreVote) != 0);
            case DoubleCoreStatus:
                return Status(!CoreClocksNeverStart && (VoteValue & DoubleCoreVote) != 0);
            case uint at when at == _engine + EngineStatus:
                return Status(!EngineClockNeverStarts && (VoteValue & _engineVote) != 0);
            case uint at when at == _engine + GeneratorCommand:
                return GeneratorNeverSettles && _appliedConfig != ConfigValue ? GeneratorUpdate : 0;
            case uint at when at == _engine + GeneratorConfig:
                return ConfigValue;
            case uint at when at == _engine + GeneratorLevels:
                return LevelsValue;
            default:
                _ledger.Violation($"clock controller: read of 0x{offset:X}, which the bench has no model of");
                return 0;
        }
    }

    /// <inheritdoc/>
    public void Write32(uint offset, uint value)
    {
        switch (offset)
        {
            case Vote:
                if (IgnoresVotes)
                {
                    break;
                }

                if ((VoteValue & ~value) != 0)
                {
                    _ledger.Violation($"clock controller: votes 0x{VoteValue & ~value:X} taken back");
                }

                VoteValue = value;
                break;
            case uint at when at == _engine + GeneratorConfig:
                ConfigValue = value;
                break;
            case uint at when at == _engine + GeneratorCommand:
                if ((value & GeneratorUpdate) != 0 && !GeneratorNeverSettles)
                {
                    _appliedConfig = ConfigValue;
                }

                break;
            default:
                _ledger.Violation($"clock controller: write of 0x{value:X} to 0x{offset:X}, which the bench has no model of");
                break;
        }
    }

    private static uint Status(bool runs)
    {
        return runs ? 0 : ClockOff;
    }
}
