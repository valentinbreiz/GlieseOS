using GlieseOS.Drivers.I2c;

namespace GlieseOS.Drivers.Qualcomm;

/// <summary>
/// An I2C bus on a serial engine of the SW5100, brought up from nothing: the engine's clocks,
/// then the bus's two pins, then the engine itself. The order is the point: a register of an
/// engine whose bus clock is off stops the machine, so the engine is not touched before its
/// clocks are known to run.
/// </summary>
internal sealed class Sw5100I2cBus
{
    private readonly Sw5100QupClocks _clocks;
    private readonly Sw5100Pins _pins;
    private readonly GeniI2cMaster _master;
    private readonly GeniI2cBoard _board;
    private readonly IDriverLog _log;

    /// <param name="engine">The serial engine's registers.</param>
    /// <param name="clocks">The clock controller's.</param>
    /// <param name="pins">The pin controller's.</param>
    /// <param name="board">Which pins the bus is on.</param>
    public Sw5100I2cBus(IRegisters engine, IRegisters clocks, IRegisters pins, GeniI2cBoard board, IDelay delay, IDriverLog log)
    {
        _clocks = new Sw5100QupClocks(clocks, delay, log);
        _pins = new Sw5100Pins(pins);
        _master = new GeniI2cMaster(engine, delay, log);
        _board = board;
        _log = log;
    }

    /// <summary>The bus, for transfers, once <see cref="Start"/> returned null.</summary>
    public GeniI2cMaster Master => _master;

    /// <summary>Brings the bus up.</summary>
    /// <returns>Null when transfers can be made, else the step that did not pass.</returns>
    public string? Start()
    {
        string? failure = _clocks.Enable();
        if (failure is not null)
        {
            return failure;
        }

        _log.Stage("pins: reading the bus's two");
        uint data = _pins.Control(_board.DataPin);
        uint clock = _pins.Control(_board.ClockPin);
        _pins.UseFunction(_board.DataPin, _board.PinFunction, PinPull.Up);
        _pins.UseFunction(_board.ClockPin, _board.PinFunction, PinPull.Up);
        _log.Stage($"pins: {_board.DataPin} {data:X} > {_pins.Control(_board.DataPin):X}, {_board.ClockPin} {clock:X} > {_pins.Control(_board.ClockPin):X}");

        return _master.Start();
    }
}
