using GlieseOS.Drivers.Qualcomm;

namespace GlieseOS.Drivers.Bench;

/// <summary>
/// The registers a bench puts in the place of the memory windows of a bus's node: the models
/// of the bus's controller (a serial engine, an SD controller), of the clock controller and
/// of the pin controller. Both kinds of bus have their windows in that order.
/// </summary>
internal sealed class BenchRegisters : IRegisterProvider
{
    private readonly IRegisters _engine;
    private readonly IRegisters _clocks;
    private readonly IRegisters _pins;

    public BenchRegisters(IRegisters engine, IRegisters clocks, IRegisters pins)
    {
        _engine = engine;
        _clocks = clocks;
        _pins = pins;
    }

    /// <inheritdoc/>
    public IRegisters Open(int resourceIndex)
    {
        return resourceIndex switch
        {
            GeniI2cDriver.EngineResource => _engine,
            GeniI2cDriver.ClocksResource => _clocks,
            _ => _pins,
        };
    }
}
