using GlieseOS.Drivers.Sdio;

namespace GlieseOS.Drivers.Qualcomm;

/// <summary>
/// The SDIO bus of the watch's WiFi chip, brought up from nothing: the controller's clocks,
/// then the bus's pins, then the controller, then the chip's power, then the card. The order
/// is the point: a register of a controller whose bus clock is off stops the machine, so the
/// controller is not touched before its clocks are known to run, and the chip is only turned
/// on once the bus it wakes up on is there.
/// <para>
/// A card that is not found is looked for again, the chip turned off and the controller
/// started anew in between. The watch's own kernel looks once each time it is told a card may
/// be there, and cuts the bus's power when it finds none. A controller started anew with its
/// bus powered asks for the same cut, which leaves the lines marked as on 1.8 V from the
/// second try on, as that kernel's are once it has looked in vain.
/// </para>
/// <para>
/// The watch's controller was seen to take the first question and say nothing of how it went,
/// on a start whose code up to there had passed three hours before. What the controller, the
/// clocks and the clock's line read at a lost question is said, the cause not being known.
/// </para>
/// </summary>
internal sealed class Sw5100SdioBus
{
    /// <summary>The strength the clock is driven with, and the command and data lines, as the watch's own kernel has them.</summary>
    private const uint ClockMilliamperes = 8;
    private const uint LineMilliamperes = 4;

    /// <summary>How long the chip is held off before it is turned on, and how long it is then given to start.</summary>
    private const uint OffMicroseconds = 20000;
    private const uint StartMicroseconds = 200000;

    /// <summary>
    /// How many times the card is looked for. The number is this driver's: the watch's own
    /// kernel looks once, at 400 kHz, the lowest speed its controller has, each time it is told to.
    /// </summary>
    private const int Tries = 3;

    /// <summary>
    /// How many times the clock's line is read to see whether it moves. The reads are 1 to
    /// 3 microseconds apart in turn, so that they do not keep step with a clock of 400 kHz.
    /// </summary>
    public const int ClockSamples = 64;
    private const uint SampleSteps = 3;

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
        _host = new SdhciMsmHost(host, _clocks, delay, log);
        _card = new SdioCard(_host, delay, log);
        _board = board;
        _delay = delay;
        _log = log;
    }

    /// <summary>The controller, for what it counted.</summary>
    public SdhciMsmHost Host => _host;

    /// <summary>The speed of the card's clock, in hertz.</summary>
    public uint ClockHertz => _clocks.Hertz;

    /// <summary>The card, to read and write once <see cref="Start"/> returned null.</summary>
    public SdioCard Card => _card;

    /// <summary>How many times the card was looked for by <see cref="Start"/>.</summary>
    public int TriesMade { get; private set; }

    /// <summary>
    /// Reads the clock's line <see cref="ClockSamples"/> times and counts the times it is high:
    /// about half of them on a line whose clock runs, none or all on one that stands still.
    /// </summary>
    public int SampleClock()
    {
        int highs = 0;
        for (uint i = 0; i < ClockSamples; i++)
        {
            if (_pins.IsHigh(_board.ClockPin))
            {
                highs++;
            }

            _delay.Wait((i % SampleSteps) + 1);
        }

        return highs;
    }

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
        TurnChipOn();
        _log.Stage($"wl: on, lines {_host.State:X}");

        failure = FindCard(first: true);
        for (int attempt = 2; failure is not null && _host.FailuresSinceStart > 0 && attempt <= Tries; attempt++)
        {
            // Only a card that left a command without an answer is looked for again: one that
            // answered, and whose answer was not the one wanted, would answer the same.
            _pins.SetLevel(_board.PowerPin, high: false);
            _delay.Wait(OffMicroseconds);
            _host.Quiet = true;
            string? restart = _host.Start();
            _host.Quiet = false;
            if (restart is not null)
            {
                return restart;
            }

            TurnChipOn();
            _log.Stage($"sdio: again {attempt}, lines {_host.State:X}");
            failure = FindCard(first: false);
        }

        return failure;
    }

    /// <summary>Turns the chip on and gives it its time to start.</summary>
    private void TurnChipOn()
    {
        _pins.SetLevel(_board.PowerPin, high: true);
        _delay.Wait(StartMicroseconds);
    }

    /// <summary>Looks for the card once, and says what the controller read when a command was lost.</summary>
    /// <param name="first">The first time, the registers a command needs are said as well.</param>
    private string? FindCard(bool first)
    {
        TriesMade++;
        string? failure = _card.Start();
        if (failure is not null && _host.FailuresSinceStart > 0)
        {
            // The command, its status and the lines once they were let go of; then the rest.
            _log.Stage($"sdio: lost {_host.LastFailedCommand} {_host.LastFailedStatus:X} {_host.State:X}");
            _host.ReportLost(withRegisters: first);
            if (first)
            {
                _clocks.Report();
            }
        }

        // Said for a card that was found as for one that was not: the first tells what the
        // second should read.
        _log.Stage($"sdpin: clock high {SampleClock()} of {ClockSamples}");
        return failure;
    }
}
