using System;
using GlieseOS.Drivers.Serial;

namespace GlieseOS.Drivers.Qualcomm;

/// <summary>
/// A serial line on a serial engine of the SW5100, brought up from nothing: the engine's
/// clocks, then the engine, which first talks to itself, then the line's four pins once
/// somebody opens it. A register of an engine whose bus clock is off stops the machine, so
/// the engine is not touched before its clocks are known to run.
/// <para>
/// The talk with itself, its wires joined inside it, is timed. An engine looks at the line 16
/// or 32 times for a bit, by its version, and the time its bytes take says which. It also
/// tells, when the device at the other end says nothing, that the line is not at fault.
/// </para>
/// </summary>
internal sealed class Sw5100Uart : ISerialLine
{
    /// <summary>The speed a device is first spoken to at, which the engine tries on itself.</summary>
    public const uint FirstSpeed = 115200;

    /// <summary>How many times an engine looks at the line for a bit: the recent ones, and the older.</summary>
    private const uint FewSamples = 16;
    private const uint ManySamples = 32;

    /// <summary>What the engine says to itself: enough for its FIFO to be filled more than once, some 6 ms.</summary>
    private const int TalkBytes = 72;
    private const int MostTalks = 3;
    private const uint BitsPerFrame = 10;
    private const uint LastByteMicroseconds = 5000;

    private const ulong MicrosecondsPerSecond = 1000000;

    private readonly Sw5100QupClocks _clocks;
    private readonly Sw5100UartClock _clock;
    private readonly Sw5100Pins _pins;
    private readonly GeniUart _engine;
    private readonly GeniUartBoard _board;
    private readonly IDelay _delay;
    private readonly IDriverLog _log;
    private readonly Func<ulong> _now;

    /// <param name="engine">The serial engine's registers.</param>
    /// <param name="clocks">The clock controller's.</param>
    /// <param name="pins">The pin controller's.</param>
    /// <param name="board">Which pins the line is on.</param>
    /// <param name="now">The time, in microseconds since any moment.</param>
    public Sw5100Uart(IRegisters engine, IRegisters clocks, IRegisters pins, GeniUartBoard board, IDelay delay, IDriverLog log, Func<ulong> now)
    {
        _clocks = new Sw5100QupClocks(clocks, board.Engine, delay, log);
        _clock = new Sw5100UartClock(clocks, board.Engine, delay, log);
        _pins = new Sw5100Pins(pins);
        _engine = new GeniUart(engine, delay, log);
        _board = board;
        _delay = delay;
        _log = log;
        _now = now;
    }

    public GeniUart Engine => _engine;

    /// <summary>How many times the engine looks at the line for a bit, as it was measured.</summary>
    public uint Samples { get; private set; } = FewSamples;

    /// <summary>The speed measured when the engine talked to itself, in bits a second, and how many bytes it heard right.</summary>
    public uint MeasuredSpeed { get; private set; }

    public int HeardRight { get; private set; }

    /// <summary>Whether that speed is the one asked for. A tenth is more than the timing of a talk is off by, and less than a wrong clock is.</summary>
    private bool IsOnTime => MeasuredSpeed is >= FirstSpeed * 9 / 10 and <= FirstSpeed * 11 / 10;

    /// <inheritdoc/>
    public uint BitsPerSecond { get; private set; }

    /// <inheritdoc/>
    public string Condition => $"lines {_engine.Lines}, {_engine.Sent} out {_engine.Received} in, stalls {_engine.Stalls} bad {_engine.BadFrames} lost {_engine.Lost}";

    /// <summary>Starts the clocks and the engine, and has it talk to itself. The line's pins are not touched.</summary>
    /// <returns>Null when the line can be opened, else the step that did not pass.</returns>
    public string? Start()
    {
        string? failure = _clocks.Enable() ?? _clock.Start() ?? _engine.Start();
        if (failure is not null)
        {
            return failure;
        }

        _log.Stage("uart: talking to itself");
        failure = Measure();
        if (failure is null && MeasuredSpeed < FirstSpeed * 3 / 4)
        {
            Samples = ManySamples;
            failure = Measure();
        }

        // A wrong speed would be heard as noise by the device: better to stop on its figure.
        return failure ?? (IsOnTime ? null : $"line at {MeasuredSpeed} bits a second, not {FirstSpeed}");
    }

    /// <inheritdoc/>
    public bool CanRun(uint bitsPerSecond)
    {
        return _clock.Find(bitsPerSecond, Samples) is not null;
    }

    /// <inheritdoc/>
    public void Rest()
    {
        _engine.Stop();
        BitsPerSecond = 0;
        _pins.UseFunction(_board.ClearToSendPin, 0, PinPull.None);
        _pins.UseFunction(_board.ReadyPin, 0, PinPull.Up);
        _pins.UseFunction(_board.SendPin, 0, PinPull.Up);
        _pins.UseFunction(_board.ReceivePin, 0, PinPull.None);
    }

    /// <inheritdoc/>
    public string? Open(uint bitsPerSecond)
    {
        string? failure = Tune(bitsPerSecond);
        if (failure is not null)
        {
            return failure;
        }

        if (BitsPerSecond == 0)
        {
            _pins.UseFunction(_board.SendPin, _board.PinFunction, PinPull.Up);
            _pins.UseFunction(_board.ReceivePin, _board.PinFunction, PinPull.None);
            _pins.UseFunction(_board.ClearToSendPin, _board.PinFunction, PinPull.None);
            _pins.UseFunction(_board.ReadyPin, _board.PinFunction, PinPull.Up);
        }

        BitsPerSecond = bitsPerSecond;
        return null;
    }

    /// <inheritdoc/>
    public bool Write(ReadOnlySpan<byte> data)
    {
        return _engine.Write(data);
    }

    /// <inheritdoc/>
    public int Read(Span<byte> into)
    {
        return _engine.Read(into);
    }

    /// <summary>Puts the engine's clock on a speed, and has the engine listen at it.</summary>
    private string? Tune(uint bitsPerSecond)
    {
        if (_clock.Find(bitsPerSecond, Samples) is not UartRate rate)
        {
            return $"no clock for {bitsPerSecond} bits a second";
        }

        _engine.Stop();
        return _clock.Use(rate) ?? _engine.Listen(rate, _clock.PickedByEngine);
    }

    /// <summary>
    /// Has the engine talk to itself until its speed is the right one, a few times at most. The
    /// processor can be held up during a talk, which makes it look slower and never faster: the
    /// fastest is the one that counts.
    /// </summary>
    private string? Measure()
    {
        uint fastest = 0;
        for (int i = 0; i < MostTalks && (i == 0 || !IsOnTime); i++)
        {
            string? failure = Talk();
            if (failure is not null)
            {
                return failure;
            }

            fastest = Math.Max(fastest, MeasuredSpeed);
        }

        MeasuredSpeed = fastest;
        return null;
    }

    /// <summary>Has the engine say something with its wires joined, times it, and counts what it hears.</summary>
    private string? Talk()
    {
        _engine.JoinWires(true);
        string? failure = Tune(FirstSpeed);
        if (failure is not null)
        {
            return failure;
        }

        Span<byte> said = stackalloc byte[TalkBytes];
        for (int i = 0; i < said.Length; i++)
        {
            said[i] = (byte)((i * 37) ^ 0x5A);
        }

        ulong start = _now();
        bool sent = _engine.Write(said);
        ulong took = _now() - start;
        _delay.Wait(LastByteMicroseconds);
        Span<byte> heard = stackalloc byte[TalkBytes];
        int count = _engine.Read(heard);
        _engine.JoinWires(false);

        HeardRight = 0;
        while (HeardRight < count && heard[HeardRight] == said[HeardRight])
        {
            HeardRight++;
        }

        MeasuredSpeed = took == 0 ? 0 : (uint)(TalkBytes * BitsPerFrame * MicrosecondsPerSecond / took);
        _log.Stage($"uart: {HeardRight} right of {TalkBytes}, {took} us, by {Samples}");

        // What it hears is only said: an engine that sends and does not hear itself can still
        // hear the device. One that does not send has no use.
        return sent ? null : $"engine does not send ({_engine.LastFault:X})";
    }
}
