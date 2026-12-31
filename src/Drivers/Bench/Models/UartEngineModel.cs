using System;
using System.Collections.Generic;

namespace GlieseOS.Drivers.Bench.Models;

/// <summary>
/// A model of a serial engine of the SW5100 set up as a UART, in FIFO mode: its two halves,
/// the two FIFOs, the flow control, and bytes that take the time their speed gives them. It
/// was written from the same documents as the driver and is no proof of the hardware.
/// <para>
/// It refuses: a register read while the engine's bus clock is off, a register it has no
/// model of, a word pushed or popped out of turn, a command given while one runs, a clock
/// changed under a half that runs. A byte that comes at another speed than the engine's is
/// heard badly framed, and one that finds the FIFO full is lost.
/// </para>
/// </summary>
internal sealed class UartEngineModel : IRegisters
{
    private const uint EngineStatus = 0x40;
    private const uint MasterClockConfig = 0x48;
    private const uint SlaveClockConfig = 0x4C;
    private const uint InterfaceDisable = 0x64;
    private const uint FirmwareRevision = 0x68;
    private const uint ClockSelect = 0x7C;
    private const uint Loopback = 0x22C;
    private const uint WireOrder = 0x240;
    private const uint ByteGranularity = 0x254;
    private const uint TxFraming = 0x25C;
    private const uint TxPacking0 = 0x260;
    private const uint TxPacking1 = 0x264;
    private const uint TxWordLength = 0x268;
    private const uint TxLength = 0x270;
    private const uint RxPacking0 = 0x284;
    private const uint RxPacking1 = 0x288;
    private const uint RxWordLength = 0x28C;
    private const uint ReadyControl = 0x2AC;
    private const uint MasterCommand = 0x600;
    private const uint MasterCommandControl = 0x604;
    private const uint MasterStatus = 0x610;
    private const uint MasterEnable = 0x614;
    private const uint MasterClear = 0x618;
    private const uint SlaveCommand = 0x630;
    private const uint SlaveCommandControl = 0x634;
    private const uint SlaveStatus = 0x640;
    private const uint SlaveEnable = 0x644;
    private const uint SlaveClear = 0x648;
    private const uint TxFifo = 0x700;
    private const uint RxFifo = 0x780;
    private const uint TxFifoStatus = 0x800;
    private const uint RxFifoStatus = 0x804;
    private const uint RxReadyWatermark = 0x814;
    private const uint LineLevels = 0x908;
    private const uint DmaTxClear = 0xC44;
    private const uint DmaRxClear = 0xD44;
    private const uint InterruptEnable = 0xE1C;
    private const uint HardwareParameters0 = 0xE24;
    private const uint HardwareParameters1 = 0xE28;

    /// <summary>The registers that only hold what is written to them.</summary>
    private static readonly uint[] s_plain =
    [
        0x20, 0x24, 0x28, MasterClockConfig, SlaveClockConfig, ClockSelect, Loopback, WireOrder, ByteGranularity, 0x258, TxFraming,
        TxPacking0, TxPacking1, TxWordLength, 0x26C, TxLength, 0x280, RxPacking0, RxPacking1, RxWordLength, 0x294, 0x2A4, 0x2A8,
        ReadyControl, MasterEnable, SlaveEnable, 0x80C, 0x810, RxReadyWatermark, 0xE18, InterruptEnable, 0xE30,
    ];

    private const uint MasterActive = 1u << 0;
    private const uint SlaveActive = 1u << 12;
    private const uint CommandDone = 1u << 0;
    private const uint CommandOverrun = 1u << 1;
    private const uint CommandCancelled = 1u << 4;
    private const uint CommandAborted = 1u << 5;
    private const uint FramingWrong = 1u << 10;
    private const uint FifoWriteError = 1u << 25;
    private const uint RunCommand = 1u << 27;
    private const uint IgnoreClearToSend = 1u << 1;
    private const uint ReadyByHand = 1u << 31;
    private const uint NotReady = 1u << 1;
    private const uint PullUp = 3;

    private const int BytesPerWord = 4;
    private const double BitsPerFrame = 10;

    /// <summary>How far two speeds can be apart and still be heard: three parts in a hundred.</summary>
    private const double Heard = 0.03;

    private readonly BenchLedger _ledger;
    private readonly ClockControllerModel _clocks;
    private readonly PinControllerModel _pins;
    private readonly UartWires _wires;
    private readonly ISerialPeer _peer;
    private readonly Func<double> _now;

    private readonly Dictionary<uint, uint> _registers = [];
    private readonly Queue<byte> _txBytes = new();
    private readonly Queue<byte> _rxFifo = new();

    private uint _masterStatus;
    private uint _slaveStatus;
    private bool _sending;
    private bool _listening;
    private uint _left;
    private uint _toPush;
    private double _txAt;
    private double _rxAt;

    /// <param name="wires">The pins of the line.</param>
    /// <param name="peer">What is at the line's other end.</param>
    /// <param name="now">The time, in microseconds.</param>
    public UartEngineModel(BenchLedger ledger, ClockControllerModel clocks, PinControllerModel pins, UartWires wires, ISerialPeer peer, Func<double> now)
    {
        _ledger = ledger;
        _clocks = clocks;
        _pins = pins;
        _wires = wires;
        _peer = peer;
        _now = now;

        // What someone could have left: a parity, and bytes for a DMA.
        _registers[TxFraming] = 1;
        _registers[0x280] = 0x18;
        _registers[0x258] = 1;
        _registers[InterruptEnable] = 0xF;
    }

    /// <summary>What the engine says it is: 2 is a UART.</summary>
    public uint Protocol { get; set; } = 2;

    public bool FifoInterfaceDisabled { get; set; }

    public uint FifoDepth { get; set; } = 16;

    /// <summary>How many times the engine looks at the line for a bit: 16, or 32 for an older one.</summary>
    public uint Samples { get; set; } = 16;

    /// <summary>An engine whose clock is not what its settings say, in parts of it.</summary>
    public double ClockIsOffBy { get; set; } = 1;

    /// <summary>An engine that does not hear itself, one that takes no command to send, and one that does not take a cancellation.</summary>
    public bool DoesNotHearItself { get; set; }

    public bool NeverSends { get; set; }

    public bool IgnoresCancel { get; set; }

    /// <summary>An engine the boot firmware left listening.</summary>
    public bool Listening
    {
        get => _listening;
        set => _listening = value;
    }

    /// <summary>How many bytes were lost for want of room, and how many came while nothing listened.</summary>
    public int Overruns { get; private set; }

    public int Unheard { get; private set; }

    public int Aborted { get; private set; }

    /// <summary>Whether an event of the engine would raise its interrupt line.</summary>
    public bool RaisesInterrupts => (Plain(InterruptEnable) & 0xF) != 0;

    /// <summary>The speed the engine runs the line at.</summary>
    public double Speed
    {
        get
        {
            uint divider = (Plain(MasterClockConfig) >> 4) & 0xFFF;
            return divider == 0 || !_clocks.EngineRuns ? 0 : _clocks.UartHertz(Plain(ClockSelect) & 7) * ClockIsOffBy / divider / Samples;
        }
    }

    /// <summary>Whether the line says to the other end that somebody is ready.</summary>
    public bool SaysReady
    {
        get
        {
            if (!_pins.HasFunction(_wires.Ready, _wires.Function))
            {
                return !_pins.IsOutput(_wires.Ready) && (_pins[_wires.Ready] & 3) != PullUp;
            }

            uint control = Plain(ReadyControl);
            return (control & ReadyByHand) != 0 ? (control & NotReady) == 0 : _rxFifo.Count < Plain(RxReadyWatermark);
        }
    }

    private bool Joined => Plain(Loopback) == 3;

    /// <inheritdoc/>
    public uint Read32(uint offset)
    {
        if (!Reachable(offset))
        {
            return 0;
        }

        Pass();
        switch (offset)
        {
            case EngineStatus:
                return (_sending ? MasterActive : 0) | (_listening ? SlaveActive : 0);
            case InterfaceDisable:
                return FifoInterfaceDisabled ? 1u : 0u;
            case FirmwareRevision:
                return (Protocol << 8) | 4;
            case HardwareParameters0:
            case HardwareParameters1:
                return (FifoDepth << 16) | (32u << 24);
            case MasterStatus:
                return _masterStatus & Plain(MasterEnable);
            case SlaveStatus:
                return _slaveStatus & Plain(SlaveEnable);
            case TxFifoStatus:
                return (uint)((_txBytes.Count + BytesPerWord - 1) / BytesPerWord);
            case RxFifoStatus:
                return (uint)_rxFifo.Count | (_rxFifo.Count > 0 ? 0x90000000 : 0);
            case RxFifo:
                if (_rxFifo.Count == 0)
                {
                    _ledger.Violation("uart: the RX FIFO was read while empty");
                    return 0;
                }

                // Only the low byte is one that came.
                return 0xA5A5A500 | _rxFifo.Dequeue();
            case LineLevels:
                return 1u | (_peer.IsReady ? 0 : 2u);
            default:
                if (IsPlain(offset))
                {
                    return Plain(offset);
                }

                _ledger.Violation($"uart: read of 0x{offset:X}, which the bench has no model of");
                return 0;
        }
    }

    /// <inheritdoc/>
    public void Write32(uint offset, uint value)
    {
        if (!Reachable(offset))
        {
            return;
        }

        Pass();
        switch (offset)
        {
            case MasterCommand:
                Send(value);
                break;
            case SlaveCommand:
                Listen(value);
                break;
            case MasterCommandControl:
                if (End(value, _sending, ref _masterStatus))
                {
                    _sending = false;
                    _txBytes.Clear();
                }

                break;
            case SlaveCommandControl:
                if (End(value, _listening, ref _slaveStatus))
                {
                    _listening = false;
                }

                break;
            case MasterClear:
                _masterStatus &= ~value;
                break;
            case SlaveClear:
                _slaveStatus &= ~value;
                break;
            case DmaTxClear:
            case DmaRxClear:
                break;
            case TxFifo:
                Push(value);
                break;
            case MasterClockConfig when _sending:
            case SlaveClockConfig when _listening:
            case ClockSelect when _sending || _listening:
                _ledger.Violation("uart: a clock was changed under a half that runs");
                break;
            case ClockSelect when (_clocks.LevelsValue & 1) == 0:
                _ledger.Violation("uart: told to pick a clock, with no table to pick from");
                break;
            case Loopback or WireOrder or TxFraming or TxPacking0 or TxPacking1 or 0x280 or RxPacking0 or RxPacking1 or RxWordLength or 0x258 when _sending || _listening:
                _ledger.Violation($"uart: 0x{offset:X} was set under a half that runs");
                break;
            default:
                if (IsPlain(offset))
                {
                    _registers[offset] = value;
                    break;
                }

                _ledger.Violation($"uart: write of 0x{value:X} to 0x{offset:X}, which the bench has no model of");
                break;
        }
    }

    private bool Reachable(uint offset)
    {
        if (_clocks.BusClocksRun)
        {
            return true;
        }

        _ledger.Violation($"uart: register 0x{offset:X} touched while the wrapper's bus clocks are off, which stops the watch");
        return false;
    }

    private static bool IsPlain(uint offset)
    {
        return Array.IndexOf(s_plain, offset) >= 0;
    }

    private uint Plain(uint offset)
    {
        return _registers.TryGetValue(offset, out uint value) ? value : 0;
    }

    private void Send(uint command)
    {
        if (_sending)
        {
            _ledger.Violation("uart: a command to send was given while one runs");
            _masterStatus |= CommandOverrun;
            return;
        }

        if (command != RunCommand || Plain(TxPacking0) != 0x4380E || Plain(TxPacking1) != 0xC3E0E || Plain(ByteGranularity) != 0
            || Plain(TxWordLength) != 8 || (Plain(TxFraming) & 1) != 0 || Plain(WireOrder) != 0x431C || Plain(0x258) != 0)
        {
            _ledger.Violation("uart: a command to send with the engine not set for bytes of 8 bits without parity, four to a word");
        }

        _sending = true;
        _left = Plain(TxLength);
        _toPush = _left;
        _txAt = _now();
        _txBytes.Clear();
    }

    private void Listen(uint command)
    {
        if (_listening)
        {
            _ledger.Violation("uart: a command to listen was given while one runs");
            return;
        }

        if (command != RunCommand || Plain(RxPacking0) != 0xF || Plain(RxPacking1) != 0 || Plain(RxWordLength) != 8 || (Plain(0x280) & 0x18) != 0
            || Plain(MasterClockConfig) != Plain(SlaveClockConfig) || Plain(RxReadyWatermark) == 0 || Plain(RxReadyWatermark) >= FifoDepth)
        {
            _ledger.Violation("uart: a command to listen with the engine not set for bytes of 8 bits without parity, one to a word");
        }

        _listening = true;
        _rxAt = _now();
    }

    private void Push(uint word)
    {
        if (!_sending || _toPush == 0)
        {
            _ledger.Violation("uart: a word was pushed with nothing waiting for one");
            return;
        }

        if ((_txBytes.Count + BytesPerWord - 1) / BytesPerWord >= FifoDepth)
        {
            _ledger.Violation("uart: a word was pushed in a full FIFO");
            return;
        }

        if (_txBytes.Count == 0)
        {
            _txAt = _now();
        }

        for (int place = 0; place < BytesPerWord && _toPush > 0; place++, _toPush--)
        {
            _txBytes.Enqueue((byte)(word >> (8 * place)));
        }
    }

    private bool End(uint control, bool runs, ref uint status)
    {
        bool abort = (control & 2) != 0;
        if (!runs)
        {
            _ledger.Violation("uart: a command was cancelled with none running");
            return false;
        }

        if (!abort && IgnoresCancel)
        {
            return false;
        }

        Aborted += abort ? 1 : 0;
        status |= abort ? CommandAborted : CommandCancelled;
        return true;
    }

    /// <summary>Lets what the time since the last look allows go and come.</summary>
    private void Pass()
    {
        double now = _now();
        double speed = Speed;
        double took = speed <= 0 ? double.PositiveInfinity : BitsPerFrame * 1000000 / speed;
        while (_sending && !NeverSends && _txBytes.Count > 0)
        {
            bool free = Joined || (_pins.HasFunction(_wires.Send, _wires.Function) && _pins.HasFunction(_wires.ClearToSend, _wires.Function) && _peer.IsReady);
            if (!free && (Plain(TxFraming) & IgnoreClearToSend) == 0)
            {
                _txAt = now;
                break;
            }

            if (_txAt + took > now)
            {
                break;
            }

            _txAt += took;
            byte value = _txBytes.Dequeue();
            if (!Joined)
            {
                _peer.Hear(value, speed);
            }
            else if (!DoesNotHearItself)
            {
                Come(value, true);
            }

            if (--_left == 0)
            {
                _sending = false;
                _masterStatus |= CommandDone;
            }
        }

        while (!Joined && SaysReady)
        {
            // The speed of this byte: its last bit can be where the other end changes it.
            double peerSpeed = _peer.Speed;
            double peerTook = peerSpeed <= 0 ? double.PositiveInfinity : BitsPerFrame * 1000000 / peerSpeed;
            if (_rxAt + peerTook > now)
            {
                break;
            }

            if (!_peer.TrySay(_rxAt + peerTook, out byte said))
            {
                _rxAt = now - peerTook;
                break;
            }

            _rxAt += peerTook;
            bool heard = speed > 0 && Math.Abs((peerSpeed / speed) - 1) < Heard;
            Come(heard ? said : (byte)(said ^ 0x9C), heard);
        }
    }

    private void Come(byte value, bool framed)
    {
        if (!_listening || (!Joined && !_pins.HasFunction(_wires.Receive, _wires.Function)))
        {
            Unheard++;
            return;
        }

        if (!framed)
        {
            _slaveStatus |= FramingWrong;
        }

        if (_rxFifo.Count >= FifoDepth)
        {
            Overruns++;
            _slaveStatus |= FifoWriteError;
            return;
        }

        _rxFifo.Enqueue(value);
    }
}
