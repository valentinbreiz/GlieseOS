using GlieseOS.Drivers.Sdio;

namespace GlieseOS.Drivers.Qualcomm;

/// <summary>
/// The SDIO bus of the watch's WiFi chip, brought up from nothing: the controller's clocks,
/// then the bus's pins, then the controller, then the chip's power, then the card. The order
/// is the point: a register of a controller whose bus clock is off stops the machine, so the
/// controller is not touched before its clocks are known to run, and the chip is only turned
/// on once the bus it wakes up on is there.
/// </summary>
internal sealed class Sw5100SdioBus
{
    /// <summary>The strength the clock is driven with, and the command and data lines, as the watch's own kernel has them.</summary>
    private const uint ClockMilliamperes = 8;
    private const uint LineMilliamperes = 4;

    /// <summary>How long the chip is held off before it is turned on, and how long it is then given to start.</summary>
    private const uint OffMicroseconds = 20000;
    private const uint StartMicroseconds = 200000;

    private readonly Sw5100SdccClocks _clocks;
    private readonly Sw5100Pins _pins;
    private readonly SdhciMsmHost _host;
    private readonly SdioCard _card;
    private readonly SdhciMsmBoard _board;
    private readonly IDelay _delay;
    private readonly IDriverLog _log;

    /// <param name="host">The SD controller's registers.</param>
    /// <param name="clocks">The clock controller's.</param>
    /// <param name="pins">The pin controller's.</param>
    /// <param name="board">Which pins the bus and the chip are on.</param>
    public Sw5100SdioBus(IRegisters host, IRegisters clocks, IRegisters pins, SdhciMsmBoard board, IDelay delay, IDriverLog log)
    {
        _clocks = new Sw5100SdccClocks(clocks, delay, log);
        _pins = new Sw5100Pins(pins);
        _host = new SdhciMsmHost(host, delay, log);
        _card = new SdioCard(_host, delay, log);
        _board = board;
        _delay = delay;
        _log = log;
    }

    /// <summary>The controller, for what it counted.</summary>
    public SdhciMsmHost Host => _host;

    /// <summary>The card, to read and write once <see cref="Start"/> returned null.</summary>
    public SdioCard Card => _card;

    /// <summary>Whether the chip holds the line it wakes the processor with high.</summary>
    public bool HostWakeIsHigh => _pins.IsHigh(_board.HostWakePin);

    /// <summary>Brings the bus up and finds the card.</summary>
    /// <returns>Null when the card can be read and written, else the step that did not pass.</returns>
    public string? Start()
    {
        string? failure = _clocks.Enable();
        if (failure is not null)
        {
            return failure;
        }

        _log.Stage("sdpin: reading");
        uint clock = _pins.Control(_board.ClockPin);
        uint command = _pins.Control(_board.CommandPin);
        uint data = _pins.Control(_board.DataPins[0]);
        uint power = _pins.Control(_board.PowerPin);
        _log.Stage($"sdpin: was {clock:X} {command:X} {data:X} {power:X}");

        // The chip is held off while its bus is set up, so that it starts on a bus that is
        // there, and long enough for a chip the firmware left on to forget it.
        _pins.DriveOutput(_board.PowerPin, high: false);
        _pins.DriveOutput(_board.WakePin, high: false);
        _pins.UseFunction(_board.HostWakePin, 0, PinPull.Down);
        _pins.UseFunction(_board.ClockPin, _board.PinFunction, PinPull.None, ClockMilliamperes);
        _pins.UseFunction(_board.CommandPin, _board.PinFunction, PinPull.Up, LineMilliamperes);
        for (int i = 0; i < _board.DataPins.Length; i++)
        {
            _pins.UseFunction(_board.DataPins[i], _board.PinFunction, PinPull.Up, LineMilliamperes);
        }

        clock = _pins.Control(_board.ClockPin);
        command = _pins.Control(_board.CommandPin);
        data = _pins.Control(_board.DataPins[0]);
        power = _pins.Control(_board.PowerPin);
        _log.Stage($"sdpin: now {clock:X} {command:X} {data:X} {power:X}");
        _delay.Wait(OffMicroseconds);

        failure = _host.Start();
        if (failure is not null)
        {
            return failure;
        }

        _log.Stage("wl: turning the chip on");
        _pins.SetLevel(_board.PowerPin, high: true);
        _delay.Wait(StartMicroseconds);
        _log.Stage($"wl: on, lines {_host.State:X}");

        failure = _card.Start();
        if (failure is not null && _host.Failures > 0)
        {
            // What the controller read when the card did not answer: the command, its status and the lines.
            _log.Stage($"sdio: lost {_host.LastFailedCommand} {_host.LastFailedStatus:X} {_host.State:X}");
        }

        return failure;
    }
}
