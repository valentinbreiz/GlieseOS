using System;
using GlieseOS.Drivers.I2c;

namespace GlieseOS.Drivers.Qualcomm;

/// <summary>
/// An I2C master on a serial engine of a Qualcomm QUP wrapper (GENI), in FIFO mode and
/// without the engine's interrupt: a transfer gives the engine a command, feeds and empties
/// its FIFOs itself and reads the status register until the command is done. So it runs on a
/// kernel that gets no interrupt at all, which is what the watch's may be.
/// <para>
/// The engine's firmware is loaded by the boot chain: an engine set up for another protocol,
/// or with no FIFO interface, is refused by <see cref="Start"/>. Its clocks and its two pins
/// are someone else's to set up first (<see cref="Sw5100QupClocks"/>, <see cref="Sw5100Pins"/>).
/// </para>
/// </summary>
internal sealed class GeniI2cMaster : II2cController
{
    // The engine's registers.
    private const uint ForceDefault = 0x20;
    private const uint OutputControl = 0x24;
    private const uint ClockGating = 0x28;
    private const uint EngineStatus = 0x40;
    private const uint MasterClockConfig = 0x48;
    private const uint InterfaceDisable = 0x64;
    private const uint FirmwareRevision = 0x68;
    private const uint ClockSelect = 0x7C;
    private const uint ByteGranularity = 0x254;
    private const uint DmaModeEnable = 0x258;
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
    private const uint SlaveEnable = 0x644;
    private const uint SlaveClear = 0x648;
    private const uint TxFifo = 0x700;
    private const uint RxFifo = 0x780;
    private const uint RxFifoStatus = 0x804;
    private const uint TxWatermark = 0x80C;
    private const uint RxWatermark = 0x810;
    private const uint RxReadyWatermark = 0x814;
    private const uint LineLevels = 0x908;
    private const uint DmaTxClear = 0xC44;
    private const uint DmaRxClear = 0xD44;
    private const uint GsiEventEnable = 0xE18;
    private const uint InterruptEnable = 0xE1C;
    private const uint HardwareParameters0 = 0xE24;
    private const uint DmaGeneralConfig = 0xE30;

    /// <summary>The protocol the engine's firmware implements, in bits 15:8 of its revision: 3 is I2C.</summary>
    private const int ProtocolShift = 8;
    private const uint ProtocolMask = 0xFF;
    private const uint ProtocolI2c = 3;

    /// <summary>Set in the interface disable register when the engine has no FIFO interface.</summary>
    private const uint FifoInterfaceDisabled = 1u << 0;

    /// <summary>The depth of the TX FIFO, in words, in the hardware parameters.</summary>
    private const int FifoDepthShift = 16;
    private const uint FifoDepthMask = 0xFF;
    private const uint SmallestFifo = 2;

    /// <summary>Set in the engine's status while a master command runs.</summary>
    private const uint CommandActive = 1u << 0;

    // The master's status bits, which are also its enable and its clear bits.
    private const uint CommandDone = 1u << 0;
    private const uint CommandOverrun = 1u << 1;
    private const uint IllegalCommand = 1u << 2;
    private const uint CommandFailure = 1u << 3;
    private const uint CommandCancelled = 1u << 4;
    private const uint CommandAborted = 1u << 5;
    private const uint Timestamp = 1u << 6;
    private const uint NoAcknowledge = 1u << 10;
    private const uint BusProtocol = 1u << 12;
    private const uint ArbitrationLost = 1u << 13;
    private const uint DataDeassert = 1u << 22;
    private const uint DataAssert = 1u << 23;
    private const uint RxFifoReadError = 1u << 24;
    private const uint RxFifoWriteError = 1u << 25;
    private const uint RxWatermarkReached = 1u << 26;
    private const uint RxLast = 1u << 27;
    private const uint TxFifoReadError = 1u << 28;
    private const uint TxFifoWriteError = 1u << 29;
    private const uint TxWatermarkReached = 1u << 30;

    /// <summary>What ends a command badly.</summary>
    private const uint Faults = CommandOverrun | IllegalCommand | CommandFailure | NoAcknowledge | BusProtocol | ArbitrationLost;

    /// <summary>
    /// The master's events an engine in FIFO mode reports, and the three an I2C bus adds. The
    /// watch's own system reads those three in the status without enabling them; they are
    /// enabled here so that a transfer sees them whether or not the status is masked.
    /// </summary>
    private const uint MasterEvents = CommandDone | CommandOverrun | IllegalCommand | CommandFailure | CommandCancelled | CommandAborted | Timestamp
        | DataDeassert | DataAssert | RxFifoReadError | RxFifoWriteError | RxWatermarkReached | RxLast
        | TxFifoReadError | TxFifoWriteError | TxWatermarkReached
        | NoAcknowledge | BusProtocol | ArbitrationLost;

    /// <summary>The slave side's events: done, bits 5:1, bits 13:9 and its two FIFO errors.</summary>
    private const uint SlaveEvents = 0x1 | 0x3E | 0x3E00 | RxFifoReadError | RxFifoWriteError;

    private const uint AllBits = 0xFFFFFFFF;

    /// <summary>Every clock gate of the engine, and the DMA block's.</summary>
    private const uint ClockGates = 0x7F;
    private const uint DmaClockGates = 0xF;

    /// <summary>The engine's outputs, all driven by its firmware.</summary>
    private const uint OutputsDefault = 0x7F;

    /// <summary>The engine's four interrupt sources towards the processor.</summary>
    private const uint InterruptSources = 0xF;

    private const uint DmaMode = 1u << 0;

    /// <summary>A master command: the operation in bits 31:27, its parameters under it.</summary>
    private const int OperationShift = 27;
    private const uint OperationWrite = 1;
    private const uint OperationRead = 2;

    /// <summary>Parameters of an I2C command: keep the bus when it ends, and the device's address.</summary>
    private const uint KeepBus = 1u << 2;
    private const int AddressShift = 9;
    private const uint AddressMask = 0x7F;

    /// <summary>The command control register's two ways to end a command.</summary>
    private const uint CancelCommand = 1u << 2;
    private const uint AbortCommand = 1u << 1;

    /// <summary>The words waiting in the RX FIFO, in bits 24:0 of its status.</summary>
    private const uint RxWordCountMask = 0x01FFFFFF;

    /// <summary>
    /// 400 kHz from the 19.2 MHz the engine's clock runs at, as the watch's own system sets
    /// it: the serial clock divided by 2, then SCL high for 7 of its periods, low for 10, a
    /// cycle of 24.
    /// </summary>
    private const uint ClockDivider = 2;
    private const uint SclHigh = 7;
    private const uint SclLow = 10;
    private const uint SclCycle = 24;
    private const uint SerialClockEnable = 1u << 0;
    private const int DividerShift = 4;
    private const int SclHighShift = 20;
    private const int SclLowShift = 10;

    /// <summary>
    /// How a FIFO word holds bytes: four of 8 bits, the first in the low byte, each sent most
    /// significant bit first.
    /// </summary>
    private const uint Packing0 = 0x7F8FE;
    private const uint Packing1 = 0xFFEFE;
    private const int BytesPerWord = 4;

    /// <summary>How often the status is read, and how long a command and its cancellation are given.</summary>
    private const uint StepMicroseconds = 10;
    private const uint TransferMicroseconds = 20000;
    private const uint RecoveryMicroseconds = 10000;

    private readonly IRegisters _registers;
    private readonly IDelay _delay;
    private readonly IDriverLog _log;

    private uint _fifoWords;
    private bool _started;

    /// <param name="registers">The serial engine's registers, from its base.</param>
    public GeniI2cMaster(IRegisters registers, IDelay delay, IDriverLog log)
    {
        _registers = registers;
        _delay = delay;
        _log = log;
    }

    /// <summary>How many transfers were asked for, and how many did not end well.</summary>
    public int Transfers { get; private set; }

    public int Failures { get; private set; }

    /// <summary>The master status the last failed transfer ended on: 0 when the engine said nothing in time.</summary>
    public uint LastFault { get; private set; }

    /// <summary>
    /// Checks the engine is an I2C one with a FIFO interface and sets it up. Its bus clocks
    /// must run: a register of an engine whose clock is off stops the machine.
    /// </summary>
    /// <returns>Null when the engine is ready, else why it is not.</returns>
    public string? Start()
    {
        _log.Stage("se: reading what it is");
        uint revision = _registers.Read32(FirmwareRevision);
        uint protocol = (revision >> ProtocolShift) & ProtocolMask;
        if (protocol != ProtocolI2c)
        {
            return $"engine protocol {protocol}, not I2C (revision {revision:X})";
        }

        if ((_registers.Read32(InterfaceDisable) & FifoInterfaceDisabled) != 0)
        {
            return "engine has no FIFO interface";
        }

        uint depth = (_registers.Read32(HardwareParameters0) >> FifoDepthShift) & FifoDepthMask;
        if (depth < SmallestFifo)
        {
            return $"engine FIFO depth reads {depth}";
        }

        _fifoWords = depth;
        _log.Stage($"se: revision {revision:X}, FIFO {depth}");

        // Nothing pending from whoever used the engine before.
        _registers.Write32(GsiEventEnable, 0);
        _registers.Write32(MasterClear, AllBits);
        _registers.Write32(SlaveClear, AllBits);
        _registers.Write32(DmaTxClear, AllBits);
        _registers.Write32(DmaRxClear, AllBits);

        // Its clock gates open, its outputs to its firmware.
        _registers.Write32(ClockGating, _registers.Read32(ClockGating) | ClockGates);
        _registers.Write32(DmaGeneralConfig, _registers.Read32(DmaGeneralConfig) | DmaClockGates);
        _registers.Write32(OutputControl, OutputsDefault);
        _registers.Write32(ForceDefault, 1);

        // FIFO mode, with the events a transfer reads in the status.
        _registers.Write32(DmaModeEnable, _registers.Read32(DmaModeEnable) & ~DmaMode);
        _registers.Write32(RxWatermark, depth - 1);
        _registers.Write32(RxReadyWatermark, depth);
        _registers.Write32(MasterEnable, _registers.Read32(MasterEnable) | MasterEvents);
        _registers.Write32(SlaveEnable, _registers.Read32(SlaveEnable) | SlaveEvents);

        // Nothing handles the engine's interrupt line: a transfer reads the status itself.
        // Left enabled, an event would raise a line no handler ever lowers.
        _registers.Write32(InterruptEnable, _registers.Read32(InterruptEnable) & ~InterruptSources);

        _registers.Write32(ClockSelect, 0);
        _registers.Write32(MasterClockConfig, (ClockDivider << DividerShift) | SerialClockEnable);
        _registers.Write32(SclCounters, (SclHigh << SclHighShift) | (SclLow << SclLowShift) | SclCycle);

        _registers.Write32(TxPacking0, Packing0);
        _registers.Write32(TxPacking1, Packing1);
        _registers.Write32(RxPacking0, Packing0);
        _registers.Write32(RxPacking1, Packing1);
        _registers.Write32(ByteGranularity, 0);

        _started = true;
        // Both lines high, which reads 3, is a bus at rest.
        _log.Stage($"se: ready, lines {_registers.Read32(LineLevels) & 0x3}");
        return null;
    }

    /// <inheritdoc/>
    public I2cStatus Transfer(byte address, ReadOnlySpan<byte> written, Span<byte> read)
    {
        if (!_started)
        {
            return I2cStatus.ControllerError;
        }

        Transfers++;
        I2cStatus status = I2cStatus.Done;
        if (written.Length > 0)
        {
            status = Write(address, written, keepBus: read.Length > 0);
        }

        if (status == I2cStatus.Done && read.Length > 0)
        {
            status = Read(address, read);
        }

        if (status != I2cStatus.Done)
        {
            Failures++;
        }

        return status;
    }

    private I2cStatus Write(byte address, ReadOnlySpan<byte> data, bool keepBus)
    {
        _registers.Write32(MasterClear, AllBits);
        _registers.Write32(TxLength, (uint)data.Length);
        _registers.Write32(MasterCommand, Command(OperationWrite, address, keepBus));

        // The engine asks for words while its FIFO holds fewer than the watermark.
        _registers.Write32(TxWatermark, 1);

        int sent = 0;
        uint waited = 0;
        while (true)
        {
            uint status = _registers.Read32(MasterStatus);
            if ((status & Faults) != 0)
            {
                return Fail(status);
            }

            if (sent < data.Length && (status & TxWatermarkReached) != 0)
            {
                for (uint word = 1; word < _fifoWords && sent < data.Length; word++)
                {
                    uint value = 0;
                    for (int place = 0; place < BytesPerWord && sent < data.Length; place++)
                    {
                        value |= (uint)data[sent++] << (8 * place);
                    }

                    _registers.Write32(TxFifo, value);
                }

                if (sent == data.Length)
                {
                    _registers.Write32(TxWatermark, 0);
                }

                _registers.Write32(MasterClear, TxWatermarkReached);
                waited = 0;
                continue;
            }

            if ((status & CommandDone) != 0)
            {
                if (sent < data.Length)
                {
                    return Fail(status);
                }

                _registers.Write32(MasterClear, status);
                return I2cStatus.Done;
            }

            if (waited >= TransferMicroseconds)
            {
                return Fail(0);
            }

            _delay.Wait(StepMicroseconds);
            waited += StepMicroseconds;
        }
    }

    private I2cStatus Read(byte address, Span<byte> data)
    {
        _registers.Write32(MasterClear, AllBits);
        _registers.Write32(RxLength, (uint)data.Length);
        _registers.Write32(MasterCommand, Command(OperationRead, address, keepBus: false));

        int received = 0;
        uint waited = 0;
        while (true)
        {
            uint status = _registers.Read32(MasterStatus);
            if ((status & Faults) != 0)
            {
                return Fail(status);
            }

            // The events are acknowledged before the FIFO is emptied: a word that lands
            // while it is being emptied raises its event again and is not lost. The FIFO is
            // looked at on every pass anyway, event or not.
            uint events = status & (RxWatermarkReached | RxLast);
            if (events != 0)
            {
                _registers.Write32(MasterClear, events);
            }

            int before = received;
            received = Drain(data, received);

            if ((status & CommandDone) != 0)
            {
                if (received < data.Length)
                {
                    // The last word can land a moment after the command is said done.
                    _delay.Wait(StepMicroseconds);
                    received = Drain(data, received);
                }

                if (received < data.Length)
                {
                    return Fail(status);
                }

                _registers.Write32(MasterClear, AllBits);
                return I2cStatus.Done;
            }

            if (received != before)
            {
                waited = 0;
                continue;
            }

            if (waited >= TransferMicroseconds)
            {
                return Fail(0);
            }

            _delay.Wait(StepMicroseconds);
            waited += StepMicroseconds;
        }
    }

    /// <summary>Takes the words the RX FIFO holds, the first byte of each in its low byte.</summary>
    /// <returns>How many bytes of <paramref name="data"/> are filled.</returns>
    private int Drain(Span<byte> data, int received)
    {
        uint words = _registers.Read32(RxFifoStatus) & RxWordCountMask;
        for (uint word = 0; word < words; word++)
        {
            uint value = _registers.Read32(RxFifo);
            for (int place = 0; place < BytesPerWord && received < data.Length; place++)
            {
                data[received++] = (byte)(value >> (8 * place));
            }
        }

        return received;
    }

    private static uint Command(uint operation, byte address, bool keepBus)
    {
        return (operation << OperationShift) | ((address & AddressMask) << AddressShift) | (keepBus ? KeepBus : 0);
    }

    /// <summary>Ends a command that went wrong and leaves the engine ready for the next one.</summary>
    /// <param name="status">The master status it went wrong on, 0 for a command that did not end in time.</param>
    private I2cStatus Fail(uint status)
    {
        LastFault = status;
        _registers.Write32(TxWatermark, 0);

        if ((_registers.Read32(EngineStatus) & CommandActive) != 0)
        {
            _registers.Write32(MasterCommandControl, CancelCommand);
            if (!Reaches(CommandCancelled))
            {
                _registers.Write32(MasterCommandControl, AbortCommand);
                Reaches(CommandAborted);
            }
        }

        uint words = _registers.Read32(RxFifoStatus) & RxWordCountMask;
        for (uint word = 0; word < words; word++)
        {
            _registers.Read32(RxFifo);
        }

        _registers.Write32(MasterClear, AllBits);

        if (status == 0)
        {
            return I2cStatus.Timeout;
        }

        if ((status & NoAcknowledge) != 0)
        {
            return I2cStatus.NoAcknowledge;
        }

        if ((status & ArbitrationLost) != 0)
        {
            return I2cStatus.ArbitrationLost;
        }

        return (status & BusProtocol) != 0 ? I2cStatus.BusError : I2cStatus.ControllerError;
    }

    /// <summary>Waits for a bit of the master status.</summary>
    private bool Reaches(uint bit)
    {
        for (uint waited = 0; waited <= RecoveryMicroseconds; waited += StepMicroseconds)
        {
            if ((_registers.Read32(MasterStatus) & bit) != 0)
            {
                return true;
            }

            _delay.Wait(StepMicroseconds);
        }

        return false;
    }
}
