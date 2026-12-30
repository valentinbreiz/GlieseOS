using System.Collections.Generic;

namespace GlieseOS.Drivers.Bench.Models;

/// <summary>
/// A model of a serial engine of the SW5100 set up for I2C, in FIFO mode, with the devices of
/// its bus behind it: commands, the two FIFOs, the status a driver reads. It was written from
/// the same documents as the driver and is no proof of the hardware; what it proves is that
/// the driver holds together, and that it does none of the things the model refuses.
/// <para>
/// It refuses: a register read while the engine's bus clock is off, a register it has no
/// model of, a word pushed or popped out of turn, a command given while one runs. It answers
/// nothing on the bus while the bus's pins are not the engine's, or faster than 400 kHz.
/// </para>
/// <para>
/// It shows the master's status through the enable register, so an event the driver did not
/// enable is never seen. The watch's own system reads events it never enabled, so the real
/// status is likely not masked: the model takes the stricter reading of the two.
/// </para>
/// </summary>
internal sealed class SerialEngineModel : IRegisters
{
    private const uint EngineStatus = 0x40;
    private const uint MasterClockConfig = 0x48;
    private const uint InterfaceDisable = 0x64;
    private const uint FirmwareRevision = 0x68;
    private const uint TxPacking0 = 0x260;
    private const uint TxPacking1 = 0x264;
    private const uint TxLength = 0x26C;
    private const uint RxLength = 0x270;
    private const uint SclCounters = 0x278;
    private const uint RxPacking0 = 0x284;
    private const uint RxPacking1 = 0x288;
    private const uint MasterCommand = 0x600;
    private const uint MasterCommandControl = 0x604;
    private const uint MasterStatus = 0x610;
    private const uint MasterEnable = 0x614;
    private const uint MasterClear = 0x618;
    private const uint SlaveClear = 0x648;
    private const uint TxFifo = 0x700;
    private const uint RxFifo = 0x780;
    private const uint RxFifoStatus = 0x804;
    private const uint TxWatermark = 0x80C;
    private const uint LineLevels = 0x908;
    private const uint DmaTxClear = 0xC44;
    private const uint DmaRxClear = 0xD44;
    private const uint InterruptEnable = 0xE1C;
    private const uint HardwareParameters0 = 0xE24;

    /// <summary>The registers that only hold what is written to them.</summary>
    private static readonly uint[] s_plain =
    [
        0x20, 0x24, 0x28, MasterClockConfig, 0x7C, 0x254, 0x258, TxPacking0, TxPacking1, TxLength, RxLength, SclCounters,
        RxPacking0, RxPacking1, MasterEnable, 0x644, TxWatermark, 0x810, 0x814, 0xE18, InterruptEnable, 0xE30,
    ];

    private const uint CommandDone = 1u << 0;
    private const uint CommandOverrun = 1u << 1;
    private const uint IllegalCommand = 1u << 2;
    private const uint CommandFailure = 1u << 3;
    private const uint CommandCancelled = 1u << 4;
    private const uint CommandAborted = 1u << 5;
    private const uint NoAcknowledge = 1u << 10;
    private const uint RxWatermarkReached = 1u << 26;
    private const uint RxLast = 1u << 27;
    private const uint TxWatermarkReached = 1u << 30;

    private const uint OperationWrite = 1;
    private const uint OperationRead = 2;
    private const uint KeepBus = 1u << 2;

    /// <summary>The packing the bus's bytes go through unchanged with.</summary>
    private const uint Packing0 = 0x7F8FE;
    private const uint Packing1 = 0xFFEFE;

    private const uint FastestBusHertz = 400000;
    private const int BytesPerWord = 4;

    private readonly BenchLedger _ledger;
    private readonly ClockControllerModel _clocks;
    private readonly PinControllerModel _pins;
    private readonly uint _dataPin;
    private readonly uint _clockPin;
    private readonly uint _pinFunction;
    private readonly II2cSlave[] _slaves;

    private readonly Dictionary<uint, uint> _registers = [];
    private readonly Queue<uint> _rxFifo = new();

    private uint _status;
    private bool _active;

    /// <summary>Set while the running command is one the engine swallowed and will never end.</summary>
    private bool _stuck;
    private bool _writing;
    private byte _address;
    private bool _keepBus;
    private byte[] _txBytes = [];
    private int _txFilled;
    private byte[] _rxBytes = [];
    private int _rxExposed;

    /// <param name="slaves">The devices on the engine's bus.</param>
    public SerialEngineModel(BenchLedger ledger, ClockControllerModel clocks, PinControllerModel pins, uint dataPin, uint clockPin, uint pinFunction, II2cSlave[] slaves)
    {
        _ledger = ledger;
        _clocks = clocks;
        _pins = pins;
        _dataPin = dataPin;
        _clockPin = clockPin;
        _pinFunction = pinFunction;
        _slaves = slaves;
    }

    /// <summary>What the engine says it is: 3 is I2C.</summary>
    public uint Protocol { get; set; } = 3;

    public bool FifoInterfaceDisabled { get; set; }

    public uint FifoDepth { get; set; } = 16;

    /// <summary>An engine whose commands never end, and one that does not take a cancellation either.</summary>
    public bool CommandsNeverEnd { get; set; }

    public bool IgnoresCancel { get; set; }

    /// <summary>Status bits the next command ends on in place of running, and the same for the next read only.</summary>
    public uint FaultOnNextCommand { get; set; }

    public uint FaultOnNextRead { get; set; }

    /// <summary>A device that refuses the last byte of the next write, once the engine has sent them all.</summary>
    public bool RefuseNextWrite { get; set; }

    /// <summary>How many words of a read land in the FIFO at a time: 0 for all of them at once.</summary>
    public int RxChunkWords { get; set; }

    /// <summary>How many registers were read or written, and how many commands were given.</summary>
    public int Accesses { get; private set; }

    public int Commands { get; private set; }

    /// <summary>The frequency of the bus at the last command.</summary>
    public uint LastBusHertz { get; private set; }

    /// <summary>Whether the bus was kept by the last command, for a repeated start that has not come.</summary>
    public bool BusHeld { get; private set; }

    /// <summary>How many commands started on a bus the command before had kept: repeated starts.</summary>
    public int RepeatedStarts { get; private set; }

    /// <summary>How many commands a cancellation ended, and how many an abort did.</summary>
    public int Cancelled { get; private set; }

    public int Aborted { get; private set; }

    /// <summary>Whether an event of the engine would raise its interrupt line.</summary>
    public bool RaisesInterrupts => (Plain(InterruptEnable) & 0xF) != 0;

    /// <inheritdoc/>
    public uint Read32(uint offset)
    {
        if (!Reachable(offset))
        {
            return 0;
        }

        switch (offset)
        {
            case EngineStatus:
                return _active ? 1u : 0u;
            case InterfaceDisable:
                return FifoInterfaceDisabled ? 1u : 0u;
            case FirmwareRevision:
                return (Protocol << 8) | 0x10000;
            case HardwareParameters0:
                return (FifoDepth << 16) | (32u << 24);
            case MasterStatus:
                uint status = _status;
                if (_active && _writing && _txFilled < _txBytes.Length && Plain(TxWatermark) > 0)
                {
                    status |= TxWatermarkReached;
                }

                return status & Plain(MasterEnable);
            case RxFifoStatus:
                return (uint)_rxFifo.Count;
            case RxFifo:
                return PopRx();
            case LineLevels:
                return Wired() ? 3u : 0u;
            default:
                if (IsPlain(offset))
                {
                    return Plain(offset);
                }

                _ledger.Violation($"serial engine: read of 0x{offset:X}, which the bench has no model of");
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

        switch (offset)
        {
            case MasterCommand:
                Start(value);
                break;
            case MasterCommandControl:
                End(value);
                break;
            case MasterClear:
                _status &= ~value;
                break;
            case SlaveClear:
            case DmaTxClear:
            case DmaRxClear:
                break;
            case TxFifo:
                PushTx(value);
                break;
            default:
                if (IsPlain(offset))
                {
                    _registers[offset] = value;
                    break;
                }

                _ledger.Violation($"serial engine: write of 0x{value:X} to 0x{offset:X}, which the bench has no model of");
                break;
        }
    }

    private bool Reachable(uint offset)
    {
        Accesses++;
        if (_clocks.BusClocksRun)
        {
            return true;
        }

        _ledger.Violation($"serial engine: register 0x{offset:X} touched while the wrapper's bus clocks are off, which stops the watch");
        return false;
    }

    private static bool IsPlain(uint offset)
    {
        for (int i = 0; i < s_plain.Length; i++)
        {
            if (s_plain[i] == offset)
            {
                return true;
            }
        }

        return false;
    }

    private uint Plain(uint offset)
    {
        return _registers.TryGetValue(offset, out uint value) ? value : 0;
    }

    private bool Wired()
    {
        return _pins.IsBusLine(_dataPin, _pinFunction) && _pins.IsBusLine(_clockPin, _pinFunction);
    }

    private void Start(uint command)
    {
        Commands++;
        if (_active)
        {
            // A command given over one the engine swallowed changes nothing. Over one that
            // runs, it is the driver's fault.
            if (!_stuck)
            {
                _ledger.Violation("serial engine: a command was given while one runs");
                _status |= CommandOverrun;
            }

            return;
        }

        uint operation = command >> 27;
        byte address = (byte)((command >> 9) & 0x7F);
        bool keepBus = (command & KeepBus) != 0;

        uint config = Plain(MasterClockConfig);
        uint divider = (config >> 4) & 0xFFF;
        uint cycle = Plain(SclCounters) & 0x3FF;
        bool clocked = _clocks.EngineRuns && (config & 1) != 0 && divider != 0 && cycle != 0;
        if (!clocked || CommandsNeverEnd)
        {
            // A deaf engine: the command stays, and says nothing.
            _active = true;
            _stuck = true;
            _writing = false;
            _txBytes = [];
            return;
        }

        uint fault = FaultOnNextCommand;
        FaultOnNextCommand = 0;
        if (fault == 0 && operation == OperationRead)
        {
            fault = FaultOnNextRead;
            FaultOnNextRead = 0;
        }

        if (fault != 0)
        {
            _status |= fault | CommandFailure | CommandDone;
            BusHeld = false;
            return;
        }

        if (Plain(TxPacking0) != Packing0 || Plain(TxPacking1) != Packing1 || Plain(RxPacking0) != Packing0 || Plain(RxPacking1) != Packing1)
        {
            _ledger.Violation("serial engine: the packing registers are not set for bytes in the order they are sent");
        }

        if (BusHeld)
        {
            if (address != _address)
            {
                _ledger.Violation($"serial engine: the bus was kept for 0x{_address:X2} and the next command names 0x{address:X2}");
            }
            else
            {
                RepeatedStarts++;
            }
        }

        LastBusHertz = _clocks.EngineHertz / divider / cycle;
        II2cSlave? slave = Find(address);
        if (slave is null || !Wired() || LastBusHertz > FastestBusHertz)
        {
            _status |= NoAcknowledge | CommandFailure | CommandDone;
            BusHeld = false;
            return;
        }

        _address = address;
        _keepBus = keepBus;
        switch (operation)
        {
            case OperationWrite:
                _active = true;
                _writing = true;
                _txBytes = new byte[Plain(TxLength)];
                _txFilled = 0;
                if (_txBytes.Length == 0)
                {
                    FinishWrite(slave);
                }

                break;
            case OperationRead:
                _active = true;
                _writing = false;
                _rxBytes = new byte[Plain(RxLength)];
                _rxExposed = 0;
                slave.Read(address, _rxBytes);
                ExposeRx();
                break;
            default:
                _status |= IllegalCommand | CommandDone;
                break;
        }
    }

    private void PushTx(uint word)
    {
        if (!_active || !_writing || _txFilled >= _txBytes.Length)
        {
            _ledger.Violation("serial engine: a word was pushed with no write waiting for one");
            return;
        }

        for (int place = 0; place < BytesPerWord && _txFilled < _txBytes.Length; place++)
        {
            _txBytes[_txFilled++] = (byte)(word >> (8 * place));
        }

        if (_txFilled == _txBytes.Length)
        {
            II2cSlave? slave = Find(_address);
            if (slave is not null)
            {
                FinishWrite(slave);
            }
        }
    }

    private void FinishWrite(II2cSlave slave)
    {
        _active = false;
        _writing = false;
        if (RefuseNextWrite)
        {
            RefuseNextWrite = false;
            BusHeld = false;
            _status |= NoAcknowledge | CommandFailure | CommandDone;
            return;
        }

        slave.Write(_address, _txBytes);
        if (slave.RefusesLastByte(_txBytes))
        {
            BusHeld = false;
            _status |= NoAcknowledge | CommandFailure | CommandDone;
            return;
        }

        BusHeld = _keepBus;
        _status |= CommandDone;
    }

    /// <summary>Lets the next words of a read into the FIFO, and ends the read with the last of them.</summary>
    private void ExposeRx()
    {
        int words = (_rxBytes.Length - _rxExposed + BytesPerWord - 1) / BytesPerWord;
        if (RxChunkWords > 0 && words > RxChunkWords)
        {
            words = RxChunkWords;
        }

        for (int word = 0; word < words; word++)
        {
            uint value = 0;
            for (int place = 0; place < BytesPerWord && _rxExposed < _rxBytes.Length; place++)
            {
                value |= (uint)_rxBytes[_rxExposed++] << (8 * place);
            }

            _rxFifo.Enqueue(value);
        }

        if (_rxExposed < _rxBytes.Length)
        {
            _status |= RxWatermarkReached;
            return;
        }

        _active = false;
        BusHeld = _keepBus;
        _status |= RxLast | CommandDone;
    }

    private uint PopRx()
    {
        if (_rxFifo.Count == 0)
        {
            _ledger.Violation("serial engine: the RX FIFO was read while empty");
            return 0;
        }

        uint value = _rxFifo.Dequeue();
        if (_rxFifo.Count == 0 && _active && !_writing && _rxExposed < _rxBytes.Length)
        {
            ExposeRx();
        }

        return value;
    }

    private void End(uint control)
    {
        if (!_active)
        {
            _ledger.Violation("serial engine: a command was cancelled with none running");
            return;
        }

        // An engine whose clock is off takes a cancellation no more than it took the command.
        if (_stuck && !_clocks.EngineRuns)
        {
            return;
        }

        bool abort = (control & 2) != 0;
        if (!abort && IgnoresCancel)
        {
            return;
        }

        _active = false;
        _stuck = false;
        _writing = false;
        BusHeld = false;
        _rxFifo.Clear();
        if (abort)
        {
            Aborted++;
            _status |= CommandAborted;
        }
        else
        {
            Cancelled++;
            _status |= CommandCancelled;
        }
    }

    private II2cSlave? Find(byte address)
    {
        for (int i = 0; i < _slaves.Length; i++)
        {
            if (_slaves[i].Answers(address))
            {
                return _slaves[i];
            }
        }

        return null;
    }
}
