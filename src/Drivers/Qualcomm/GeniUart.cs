using System;

namespace GlieseOS.Drivers.Qualcomm;

/// <summary>
/// A UART on a serial engine of a Qualcomm QUP wrapper (GENI), in FIFO mode and without the
/// engine's interrupt, with its two flow control wires. The engine has two halves: the main
/// one sends, a command for each write, and the secondary one listens, on one command that
/// lasts for as long as the line is open.
/// <para>
/// What comes is moved from the engine's FIFO to memory each time the line is read, and while
/// something is sent. Between two looks the engine itself tells the other end to stop when
/// its FIFO is nearly full. A word of that FIFO holds one byte: with four, a byte or two left
/// alone by a pause would share the count of the word that came after them.
/// </para>
/// <para>
/// The engine's firmware is loaded by the boot chain: an engine set up for another protocol
/// is refused by <see cref="Start"/>. Its clocks and its pins are someone else's
/// (<see cref="Sw5100Uart"/>).
/// </para>
/// </summary>
internal sealed class GeniUart
{
    // The engine's registers.
    private const uint ForceDefault = 0x20;
    private const uint OutputControl = 0x24;
    private const uint ClockGating = 0x28;
    private const uint EngineStatus = 0x40;
    private const uint MasterClockConfig = 0x48;
    private const uint SlaveClockConfig = 0x4C;
    private const uint InterfaceDisable = 0x64;
    private const uint FirmwareRevision = 0x68;
    private const uint ClockSelect = 0x7C;
    private const uint Loopback = 0x22C;
    private const uint WireOrder = 0x240;
    private const uint ByteGranularity = 0x254;
    private const uint DmaModeEnable = 0x258;
    private const uint TxFraming = 0x25C;
    private const uint TxPacking0 = 0x260;
    private const uint TxPacking1 = 0x264;
    private const uint TxWordLength = 0x268;
    private const uint TxStopBits = 0x26C;
    private const uint TxLength = 0x270;
    private const uint RxFraming = 0x280;
    private const uint RxPacking0 = 0x284;
    private const uint RxPacking1 = 0x288;
    private const uint RxWordLength = 0x28C;
    private const uint RxStaleCount = 0x294;
    private const uint TxParity = 0x2A4;
    private const uint RxParity = 0x2A8;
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
    private const uint TxWatermark = 0x80C;
    private const uint RxWatermark = 0x810;
    private const uint RxReadyWatermark = 0x814;
    private const uint LineLevels = 0x908;
    private const uint DmaTxClear = 0xC44;
    private const uint DmaRxClear = 0xD44;
    private const uint GsiEventEnable = 0xE18;
    private const uint InterruptEnable = 0xE1C;
    private const uint HardwareParameters0 = 0xE24;
    private const uint HardwareParameters1 = 0xE28;
    private const uint DmaGeneralConfig = 0xE30;

    /// <summary>The protocol the engine's firmware implements, in bits 15:8 of its revision: 2 is a UART.</summary>
    private const int ProtocolShift = 8;
    private const uint ProtocolMask = 0xFF;
    private const uint ProtocolUart = 2;

    private const uint FifoInterfaceDisabled = 1u << 0;

    /// <summary>The depth of a FIFO, in words, in its hardware parameters.</summary>
    private const int FifoDepthShift = 16;
    private const uint FifoDepthMask = 0xFF;
    private const uint SmallestFifo = 4;

    /// <summary>Set in the engine's status while each half runs a command.</summary>
    private const uint MasterActive = 1u << 0;
    private const uint SlaveActive = 1u << 12;

    // The status bits of the halves, which are also their enable and their clear bits.
    private const uint CommandDone = 1u << 0;
    private const uint CommandOverrun = 1u << 1;
    private const uint IllegalCommand = 1u << 2;
    private const uint CommandFailure = 1u << 3;
    private const uint CommandCancelled = 1u << 4;
    private const uint CommandAborted = 1u << 5;
    private const uint ParityWrong = 1u << 9;
    private const uint FramingWrong = 1u << 10;
    private const uint BreakStarted = 1u << 11;
    private const uint BreakEnded = 1u << 12;
    private const uint FifoReadError = 1u << 24;
    private const uint FifoWriteError = 1u << 25;
    private const uint RxWatermarkReached = 1u << 26;
    private const uint RxLast = 1u << 27;
    private const uint TxFifoReadError = 1u << 28;
    private const uint TxFifoWriteError = 1u << 29;

    private const uint Faults = CommandOverrun | IllegalCommand | CommandFailure | TxFifoWriteError;
    private const uint MasterEvents = CommandDone | Faults | CommandCancelled | CommandAborted | TxFifoReadError;
    private const uint SlaveErrors = ParityWrong | FramingWrong | BreakStarted | BreakEnded | FifoWriteError;
    private const uint SlaveEvents = CommandDone | CommandOverrun | IllegalCommand | CommandFailure | CommandCancelled | CommandAborted
        | SlaveErrors | FifoReadError | RxWatermarkReached | RxLast;

    private const uint AllBits = 0xFFFFFFFF;
    private const uint ClockGates = 0x7F;
    private const uint DmaClockGates = 0xF;
    private const uint OutputsDefault = 0x7F;
    private const uint InterruptSources = 0xF;
    private const uint DmaMode = 1u << 0;

    /// <summary>A command of either half: 1 in bits 31:27 sends, or listens.</summary>
    private const uint RunCommand = 1u << 27;
    private const uint CancelCommand = 1u << 2;
    private const uint AbortCommand = 1u << 1;

    private const uint SerialClockEnable = 1u << 0;
    private const int DividerShift = 4;

    /// <summary>Which wire is on which of the engine's pins, as the watch's own system sets it.</summary>
    private const uint UsualWireOrder = 0x431C;

    /// <summary>The wires of each pair joined inside the engine, for it to hear what it says.</summary>
    private const uint BothPairsJoined = 0x3;

    /// <summary>A frame: 8 bits, no parity (which has two places in the listening half), one stop bit.</summary>
    private const uint BitsPerByte = 8;
    private const uint TxParityOn = 1u << 0;
    private const uint IgnoreClearToSend = 1u << 1;
    private const uint RxParityOn = (1u << 3) | (1u << 4);
    private const uint ParityComputed = 1u << 0;

    /// <summary>How long a pause ends what came, in bits: that of sixteen bytes.</summary>
    private const uint StaleBits = 160;

    /// <summary>The wire that says ready, held by hand: a word of its own to take it, then not ready.</summary>
    private const uint ReadyByHand = 1u << 31;
    private const uint NotReady = 1u << 1;

    /// <summary>Four bytes in a word to send, the first in the low byte; one in a word that came. Each least significant bit first.</summary>
    private const uint FourBytes0 = 0x4380E;
    private const uint FourBytes1 = 0xC3E0E;
    private const uint OneByte0 = 0xF;
    private const uint OneByte1 = 0;
    private const int BytesPerWord = 4;

    private const uint TxWordCountMask = 0x0FFFFFFF;
    private const uint RxWordCountMask = 0x01FFFFFF;

    /// <summary>How often the status is read, how long the other end can hold a write up, and how long a command is given to end.</summary>
    private const uint StepMicroseconds = 10;
    private const uint HeldMicroseconds = 200000;
    private const uint RecoveryMicroseconds = 10000;

    /// <summary>What came and was not read yet. A power of two.</summary>
    private const uint KeptBytes = 4096;

    private readonly IRegisters _registers;
    private readonly IDelay _delay;
    private readonly IDriverLog _log;
    private readonly byte[] _kept = new byte[KeptBytes];

    private uint _keptIn;
    private uint _keptOut;
    private uint _txWords;

    /// <param name="registers">The serial engine's registers, from its base.</param>
    public GeniUart(IRegisters registers, IDelay delay, IDriverLog log)
    {
        _registers = registers;
        _delay = delay;
        _log = log;
    }

    /// <summary>The bytes that went and came since the engine started.</summary>
    public long Sent { get; private set; }

    public long Received { get; private set; }

    /// <summary>The writes the other end held up for good, and what the main half's status read at the last one.</summary>
    public int Stalls { get; private set; }

    public uint LastFault { get; private set; }

    /// <summary>The times a byte came badly framed, and the times one was lost for want of room.</summary>
    public int BadFrames { get; private set; }

    public int Lost { get; private set; }

    /// <summary>What the two wires that come in read: bit 0 the data, 1 at rest; bit 1 the other end's, 0 when it is ready.</summary>
    public uint Lines => _registers.Read32(LineLevels) & 0x3;

    /// <summary>
    /// Checks the engine is a UART with a FIFO interface and sets it up, neither sending nor
    /// listening. Its bus clocks must run: a register of an engine whose clock is off stops
    /// the machine.
    /// </summary>
    /// <returns>Null when the engine is ready, else why it is not.</returns>
    public string? Start()
    {
        _log.Stage("uart: reading what it is");
        uint revision = _registers.Read32(FirmwareRevision);
        uint status = _registers.Read32(EngineStatus);
        _log.Stage($"uart: revision {revision:X}, status {status:X}");
        uint protocol = (revision >> ProtocolShift) & ProtocolMask;
        if (protocol != ProtocolUart)
        {
            return $"engine protocol {protocol}, not UART (revision {revision:X})";
        }

        if ((_registers.Read32(InterfaceDisable) & FifoInterfaceDisabled) != 0)
        {
            return "engine has no FIFO interface";
        }

        _txWords = (_registers.Read32(HardwareParameters0) >> FifoDepthShift) & FifoDepthMask;
        uint rxWords = (_registers.Read32(HardwareParameters1) >> FifoDepthShift) & FifoDepthMask;
        if (_txWords < SmallestFifo || rxWords < SmallestFifo)
        {
            return $"engine FIFO depths read {_txWords} and {rxWords}";
        }

        // The events first: the end of what somebody left running is one of them.
        _registers.Write32(MasterEnable, _registers.Read32(MasterEnable) | MasterEvents);
        _registers.Write32(SlaveEnable, _registers.Read32(SlaveEnable) | SlaveEvents);
        StopListening();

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

        // FIFO mode.
        _registers.Write32(DmaModeEnable, _registers.Read32(DmaModeEnable) & ~DmaMode);
        _registers.Write32(TxWatermark, 0);
        _registers.Write32(RxWatermark, 1);
        _registers.Write32(RxReadyWatermark, rxWords - 2);

        // Nothing handles the engine's interrupt line. Left enabled, an event would raise a
        // line no handler ever lowers.
        _registers.Write32(InterruptEnable, _registers.Read32(InterruptEnable) & ~InterruptSources);

        uint order = _registers.Read32(WireOrder);
        _registers.Write32(WireOrder, UsualWireOrder);
        _registers.Write32(TxFraming, _registers.Read32(TxFraming) & ~(TxParityOn | IgnoreClearToSend));
        _registers.Write32(RxFraming, _registers.Read32(RxFraming) & ~RxParityOn);
        _registers.Write32(TxParity, _registers.Read32(TxParity) & ~ParityComputed);
        _registers.Write32(RxParity, _registers.Read32(RxParity) & ~ParityComputed);
        _registers.Write32(TxWordLength, BitsPerByte);
        _registers.Write32(RxWordLength, BitsPerByte);
        _registers.Write32(TxStopBits, 0);
        _registers.Write32(RxStaleCount, StaleBits);
        _registers.Write32(TxPacking0, FourBytes0);
        _registers.Write32(TxPacking1, FourBytes1);
        _registers.Write32(RxPacking0, OneByte0);
        _registers.Write32(RxPacking1, OneByte1);
        _registers.Write32(ByteGranularity, 0);
        _registers.Write32(Loopback, 0);
        HoldOff();

        _log.Stage($"uart: FIFO {_txWords} and {rxWords}, wires {order:X}");
        return null;
    }

    /// <summary>Sets the clock both halves sample the line with, and listens. The engine must have been stopped (<see cref="Stop"/>).</summary>
    /// <param name="rate">The clock and its divider.</param>
    /// <param name="picksClock">Whether the engine is to pick that clock itself, by its place. The watch's own system never tells a UART one.</param>
    /// <returns>Null when the engine listens, else what did not end.</returns>
    public string? Listen(UartRate rate, bool picksClock)
    {
        uint status = _registers.Read32(EngineStatus);
        if ((status & (MasterActive | SlaveActive)) != 0)
        {
            return $"engine still busy ({status:X})";
        }

        uint config = (rate.Divider << DividerShift) | SerialClockEnable;
        if (picksClock)
        {
            _registers.Write32(ClockSelect, rate.Place);
        }

        _registers.Write32(MasterClockConfig, config);
        _registers.Write32(SlaveClockConfig, config);
        _registers.Write32(SlaveClear, AllBits);
        _registers.Write32(SlaveCommand, RunCommand);

        // The wire that says ready is the engine's again: it follows the room in the FIFO.
        _registers.Write32(ReadyControl, 0);
        return null;
    }

    /// <summary>Stops listening, and says not ready. What had come and was not read is dropped.</summary>
    public void Stop()
    {
        HoldOff();
        StopListening();
        Drop();
    }

    /// <summary>Joins the engine's wires inside it, or gives them back to its pins, and stops it. The other end's readiness is not waited for while they are joined.</summary>
    public void JoinWires(bool joined)
    {
        Stop();
        uint framing = _registers.Read32(TxFraming);
        _registers.Write32(TxFraming, joined ? framing | IgnoreClearToSend : framing & ~IgnoreClearToSend);
        _registers.Write32(Loopback, joined ? BothPairsJoined : 0);
    }

    /// <summary>Sends bytes and waits until the last has left, taking what comes meanwhile.</summary>
    /// <returns>False when the other end held them up too long.</returns>
    public bool Write(ReadOnlySpan<byte> data)
    {
        if (data.IsEmpty)
        {
            return true;
        }

        _registers.Write32(MasterClear, AllBits);
        _registers.Write32(TxLength, (uint)data.Length);
        _registers.Write32(MasterCommand, RunCommand);

        int given = 0;
        uint held = 0;
        uint before = AllBits;
        while (true)
        {
            Take();
            uint status = _registers.Read32(MasterStatus);
            if ((status & Faults) != 0)
            {
                return Fail(status);
            }

            uint waiting = _registers.Read32(TxFifoStatus) & TxWordCountMask;
            if ((status & CommandDone) != 0)
            {
                if (given < data.Length)
                {
                    return Fail(status);
                }

                _registers.Write32(MasterClear, AllBits);
                Sent += data.Length;
                return true;
            }

            bool moved = waiting != before;
            for (; waiting < _txWords && given < data.Length; waiting++)
            {
                uint word = 0;
                for (int place = 0; place < BytesPerWord && given < data.Length; place++)
                {
                    word |= (uint)data[given++] << (8 * place);
                }

                _registers.Write32(TxFifo, word);
                moved = true;
            }

            before = waiting;
            if (moved)
            {
                held = 0;
                continue;
            }

            if (held >= HeldMicroseconds)
            {
                return Fail(0);
            }

            _delay.Wait(StepMicroseconds);
            held += StepMicroseconds;
        }
    }

    /// <summary>Takes what has come, without waiting for more.</summary>
    /// <returns>How many bytes of <paramref name="into"/> were filled.</returns>
    public int Read(Span<byte> into)
    {
        Take();
        int read = 0;
        while (read < into.Length && _keptOut != _keptIn)
        {
            into[read++] = _kept[_keptOut++ % KeptBytes];
        }

        return read;
    }

    /// <summary>Moves what the FIFO holds to memory, as far as there is room, and counts what went wrong on the line.</summary>
    private void Take()
    {
        uint status = _registers.Read32(SlaveStatus) & SlaveErrors;
        if (status != 0)
        {
            _registers.Write32(SlaveClear, status);
            BadFrames += (status & (ParityWrong | FramingWrong | BreakStarted)) != 0 ? 1 : 0;
            Lost += (status & FifoWriteError) != 0 ? 1 : 0;
        }

        uint words = _registers.Read32(RxFifoStatus) & RxWordCountMask;
        for (; words > 0 && _keptIn - _keptOut < KeptBytes; words--)
        {
            _kept[_keptIn++ % KeptBytes] = (byte)_registers.Read32(RxFifo);
            Received++;
        }
    }

    /// <summary>Forgets what came.</summary>
    private void Drop()
    {
        uint words = _registers.Read32(RxFifoStatus) & RxWordCountMask;
        for (; words > 0; words--)
        {
            _registers.Read32(RxFifo);
        }

        _keptIn = 0;
        _keptOut = 0;
    }

    /// <summary>Tells the other end to send nothing more.</summary>
    private void HoldOff()
    {
        _registers.Write32(ReadyControl, ReadyByHand);
        _delay.Wait(StepMicroseconds);
        _registers.Write32(ReadyControl, ReadyByHand | NotReady);
    }

    private void StopListening()
    {
        if ((_registers.Read32(EngineStatus) & SlaveActive) == 0)
        {
            return;
        }

        _registers.Write32(SlaveCommandControl, CancelCommand);
        if (!Reaches(SlaveStatus, CommandCancelled))
        {
            _registers.Write32(SlaveCommandControl, AbortCommand);
            Reaches(SlaveStatus, CommandAborted);
            _registers.Write32(ForceDefault, 1);
        }

        _registers.Write32(SlaveClear, AllBits);
    }

    /// <summary>Ends a write that went wrong and leaves the engine ready for the next one.</summary>
    /// <param name="status">The status it went wrong on, 0 for one the other end held up.</param>
    private bool Fail(uint status)
    {
        Stalls++;
        LastFault = status;
        if ((_registers.Read32(EngineStatus) & MasterActive) != 0)
        {
            _registers.Write32(MasterCommandControl, CancelCommand);
            if (!Reaches(MasterStatus, CommandCancelled))
            {
                _registers.Write32(MasterCommandControl, AbortCommand);
                Reaches(MasterStatus, CommandAborted);
                _registers.Write32(ForceDefault, 1);
            }
        }

        _registers.Write32(MasterClear, AllBits);
        return false;
    }

    private bool Reaches(uint register, uint bit)
    {
        for (uint waited = 0; waited <= RecoveryMicroseconds; waited += StepMicroseconds)
        {
            if ((_registers.Read32(register) & bit) != 0)
            {
                return true;
            }

            _delay.Wait(StepMicroseconds);
        }

        return false;
    }
}
