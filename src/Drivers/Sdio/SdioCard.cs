using System;

namespace GlieseOS.Drivers.Sdio;

/// <summary>
/// An SDIO card on an SD controller: found, given its address and selected, then read and
/// written, a register at a time or many bytes in one go. The WiFi chip of the watch is one,
/// soldered beside the SoC.
/// <para>
/// A card has up to seven functions besides function 0, which holds what the card says of
/// itself: its common registers and, in a list of tuples, who made it. Each function has
/// tuples of its own, which say the longest block it takes.
/// </para>
/// <para>
/// Many bytes are cut into commands the way the watch's own kernel cuts them: whole blocks of
/// the function's block length when there are more bytes than one command takes without
/// blocks, then the rest without blocks.
/// </para>
/// </summary>
internal sealed class SdioCard
{
    /// <summary>The commands a card is found with, and the two that read and write it.</summary>
    private const byte GoIdle = 0;
    private const byte SendRelativeAddress = 3;
    private const byte SendOperatingConditions = 5;
    private const byte SelectCard = 7;
    private const byte ReadWriteDirect = 52;
    private const byte ReadWriteExtended = 53;

    /// <summary>The answer to the operating conditions: the voltages (23:0), the functions (30:28), and ready (31).</summary>
    private const uint VoltageBits = 0x00FFFFFF;
    private const int FunctionCountShift = 28;
    private const uint FunctionCountMask = 0x7;
    private const uint Ready = 1u << 31;

    /// <summary>The window of 3.2 to 3.4 V, which a card is told when it offers it; else its own highest.</summary>
    private const uint UsualVoltages = 0x00300000;
    private const uint StandardVoltages = 0x00FFFF00;

    /// <summary>How long a card is given to say it is ready, and how often it is asked.</summary>
    private const int ReadyTries = 100;
    private const uint ReadyStepMicroseconds = 10000;

    /// <summary>The argument of the two read and write commands: write (31), the function (30:28), the address (25:9).</summary>
    private const uint WriteBit = 1u << 31;
    private const int FunctionShift = 28;
    private const int AddressShift = 9;
    private const uint AddressMask = 0x1FFFF;

    /// <summary>In an extended command: the count is of blocks (27), the address goes up with each byte (26), and the count is in 8:0.</summary>
    private const uint CountsBlocks = 1u << 27;
    private const uint IncrementAddress = 1u << 26;
    private const uint LargestBlock = 511;

    /// <summary>The most a command moves: 511 blocks, or 512 bytes without blocks, written as a count of 0.</summary>
    private const int MostBlocks = 511;
    private const int MostBytes = 512;

    /// <summary>The flags of an answer to a read or a write (15:8) that say it failed.</summary>
    private const uint RefusalFlags = 0xCB00;

    /// <summary>The card's common registers, in function 0.</summary>
    private const uint RevisionRegister = 0x00;
    private const uint FunctionEnable = 0x02;
    private const uint FunctionReady = 0x03;
    private const uint AbortRegister = 0x06;
    private const uint CapabilitiesRegister = 0x08;
    private const uint TuplesPointer = 0x09;

    /// <summary>In the card's capabilities: it moves several blocks in one command.</summary>
    private const byte ManyBlocksCapability = 0x02;

    /// <summary>The revision of the SDIO specification is the high half of the revision register; 0 is 1.00, 1 is 1.10.</summary>
    private const int SpecificationShift = 4;
    private const byte Specification100 = 0;
    private const byte Specification110 = 1;

    /// <summary>Each function's own registers start at 0x100 times its number; its block length is two bytes at 0x10 of them.</summary>
    private const uint FunctionRegisters = 0x100;
    private const uint BlockLength = 0x10;
    private const uint LongestBlock = 512;

    /// <summary>The tuples: the one that names the maker, the one that ends the list, the empty one, and how far the list is read.</summary>
    private const byte MakerTuple = 0x20;
    private const byte LastTuple = 0xFF;
    private const byte EmptyTuple = 0x00;
    private const int MakerTupleBytes = 4;
    private const uint MostTupleBytes = 512;

    /// <summary>
    /// The tuple that describes a function, when its first byte is 1: its longest block is at
    /// bytes 12 and 13. It has 28 bytes in the first SDIO specification and 42 since.
    /// </summary>
    private const byte FunctionTuple = 0x22;
    private const byte FunctionTupleKind = 0x01;
    private const uint LongestBlockAt = 12;
    private const byte FunctionTupleBytes100 = 28;
    private const byte FunctionTupleBytes = 42;

    /// <summary>How long a function is given to come up once enabled, and how often it is asked.</summary>
    private const uint EnableWaitMicroseconds = 1000000;
    private const uint EnableStepMicroseconds = 5000;

    private const uint HighestFunction = 7;

    /// <summary>
    /// How many times a register's command that was lost is sent again, and how long is waited
    /// before: twice after 1 ms, as the watch's own driver of the chip does.
    /// </summary>
    public const int TimesAgain = 2;
    public const uint AgainMicroseconds = 1000;

    private readonly ISdioHost _host;
    private readonly IDelay _delay;
    private readonly IDriverLog _log;

    /// <summary>Each function's block length as it was last set, and its longest block as its tuples give it; 0 for unknown.</summary>
    private readonly uint[] _blockLength = new uint[HighestFunction + 1];
    private readonly uint[] _longestBlock = new uint[HighestFunction + 1];

    public SdioCard(ISdioHost host, IDelay delay, IDriverLog log)
    {
        _host = host;
        _delay = delay;
        _log = log;
    }

    /// <summary>What the card answered when asked what it is: its voltages, its functions, and that it is ready.</summary>
    public uint OperatingConditions { get; private set; }

    /// <summary>How many functions the card has besides function 0.</summary>
    public uint FunctionCount { get; private set; }

    /// <summary>The address the card gave itself.</summary>
    public uint RelativeAddress { get; private set; }

    /// <summary>The revision of the card's common registers and of the SDIO specification it follows.</summary>
    public byte Revision { get; private set; }

    /// <summary>Who made the card and which one it is, 0 when the card does not say.</summary>
    public ushort Vendor { get; private set; }

    public ushort Device { get; private set; }

    /// <summary>What the card says it can do, 0 before <see cref="ReadLimits"/>.</summary>
    public byte Capabilities { get; private set; }

    /// <summary>The status of the last command that did not go through, and how many did not.</summary>
    public SdioStatus LastFailure { get; private set; }

    public int FailureCount { get; private set; }

    /// <summary>
    /// How many times a register's command was sent again because it was lost. One that went
    /// through in the end is counted here, and is no failure.
    /// </summary>
    public int AskedAgain { get; private set; }

    /// <summary>What the controller read when the last command was lost: a line for a log.</summary>
    public string LastLoss => _host.LastLoss;

    /// <summary>
    /// Set for a card that is given no more than one block in a command, though it says it
    /// takes several: what is left to try when a command of several blocks was lost.
    /// </summary>
    public bool OneBlockACommand { get; set; }

    /// <summary>Whether data longer than a block goes several blocks to a command.</summary>
    public bool MovesBlocks => (Capabilities & ManyBlocksCapability) != 0 && !OneBlockACommand;

    /// <summary>A function's longest block as its tuples give it, 0 when they were not read or do not say.</summary>
    public uint LongestBlockOf(uint function)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(function, HighestFunction);
        return _longestBlock[function];
    }

    /// <summary>A function's block length as it was last set here, 0 when it was not.</summary>
    public uint BlockLengthOf(uint function)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(function, HighestFunction);
        return _blockLength[function];
    }

    /// <summary>Changes the speed of the card's clock: the card was found, and takes either without being told.</summary>
    /// <param name="fast">The speed a found card takes, else the one a card is found at.</param>
    /// <returns>Null once the card has its clock at that speed, else what did not pass.</returns>
    public string? SetSpeed(bool fast)
    {
        return _host.SetSpeed(fast);
    }

    /// <summary>How the first question last went: <see cref="SdioStatus.Done"/> for a card that answered it, whatever came after.</summary>
    public SdioStatus FirstQuestion { get; private set; } = SdioStatus.NoAnswer;

    /// <summary>Finds the card, selects it and reads who made it.</summary>
    /// <returns>Null once the card's registers can be read, else the step that did not pass.</returns>
    public string? Start()
    {
        _log.Stage("sdio: asking for a card");
        return Start(alone: false, pauseMicroseconds: 0);
    }

    /// <summary>The same, said by the caller, with the first question asked another way: for a controller that said nothing of it.</summary>
    /// <param name="alone">Without the command that comes before the question.</param>
    /// <param name="pauseMicroseconds">How long is waited between that command and the question.</param>
    public string? Start(bool alone, uint pauseMicroseconds)
    {
        if (!alone)
        {
            // A card that was already found forgets it and waits for the question again. Nothing
            // answers this command, and how it went is not looked at: the question decides.
            _host.Send(GoIdle, 0, SdioAnswer.None, out _);
            if (pauseMicroseconds != 0)
            {
                _delay.Wait(pauseMicroseconds);
            }
        }

        SdioStatus status = _host.Send(SendOperatingConditions, 0, SdioAnswer.Unchecked, out uint conditions);
        FirstQuestion = status;
        if (status != SdioStatus.Done)
        {
            return status == SdioStatus.NoAnswer ? "no card answers" : Failure("the first question", status);
        }

        OperatingConditions = conditions;
        FunctionCount = (conditions >> FunctionCountShift) & FunctionCountMask;
        _log.Stage($"sdio: conditions {conditions:X}");
        if (FunctionCount == 0)
        {
            return $"the card has no function ({conditions:X})";
        }

        // The card starts once it is told a voltage it offers, and says when it is ready.
        uint voltages = ChooseVoltages(conditions);
        bool ready = false;
        for (int i = 0; i < ReadyTries && !ready; i++)
        {
            status = _host.Send(SendOperatingConditions, voltages, SdioAnswer.Unchecked, out conditions);
            if (status != SdioStatus.Done)
            {
                return Failure("the voltage", status);
            }

            ready = (conditions & Ready) != 0;
            if (!ready)
            {
                _delay.Wait(ReadyStepMicroseconds);
            }
        }

        OperatingConditions = conditions;
        if (!ready)
        {
            return $"the card is never ready ({conditions:X})";
        }

        status = _host.Send(SendRelativeAddress, 0, SdioAnswer.Checked, out uint address);
        if (status != SdioStatus.Done)
        {
            return Failure("its address", status);
        }

        RelativeAddress = address >> 16;
        status = _host.Send(SelectCard, RelativeAddress << 16, SdioAnswer.Checked, out _);
        if (status != SdioStatus.Done)
        {
            return Failure("its selection", status);
        }

        _log.Stage($"sdio: card {RelativeAddress:X} {conditions:X}");

        status = ReadByte(0, RevisionRegister, out byte revision);
        if (status != SdioStatus.Done)
        {
            return Failure("its revision", status);
        }

        Revision = revision;
        status = ReadMaker();
        if (status != SdioStatus.Done)
        {
            return Failure("its maker", status);
        }

        _log.Stage($"sdio: rev {Revision:X} id {Vendor:X4}:{Device:X4}");
        return null;
    }

    /// <summary>Reads a register of a function.</summary>
    /// <param name="function">The function, 0 to 7.</param>
    /// <param name="address">The register's address in the function, 17 bits.</param>
    public SdioStatus ReadByte(uint function, uint address, out byte value)
    {
        SdioStatus status = Direct(Argument(function, address), out uint answer);
        value = (byte)answer;
        return status;
    }

    /// <summary>Writes a register of a function.</summary>
    public SdioStatus WriteByte(uint function, uint address, byte value)
    {
        return Direct(Argument(function, address) | WriteBit | value, out _);
    }

    /// <summary>Reads consecutive registers of a function in one block.</summary>
    /// <param name="data">Where they go: 1 to 511 bytes.</param>
    /// <exception cref="ArgumentOutOfRangeException">No block has that length.</exception>
    public SdioStatus ReadBytes(uint function, uint address, Span<byte> data)
    {
        if (data.Length == 0 || data.Length > LargestBlock)
        {
            throw new ArgumentOutOfRangeException(nameof(data), "A block read this way has 1 to 511 bytes.");
        }

        uint argument = Argument(function, address) | IncrementAddress | (uint)data.Length;
        SdioStatus status = _host.Read(ReadWriteExtended, argument, SdioAnswer.Checked, data, data.Length, out uint answer);
        if (status == SdioStatus.Done && (answer & RefusalFlags) != 0)
        {
            status = SdioStatus.Refused;
        }

        return Note(status);
    }

    /// <summary>Tells the card the length of the blocks a function's data moves in.</summary>
    /// <param name="length">1 to 512 bytes.</param>
    /// <exception cref="ArgumentOutOfRangeException">A card has functions 1 to 7, and no block has that length.</exception>
    public SdioStatus SetBlockLength(uint function, uint length)
    {
        if (function == 0 || function > HighestFunction)
        {
            throw new ArgumentOutOfRangeException(nameof(function), "A card has functions 1 to 7.");
        }

        if (length == 0 || length > LongestBlock)
        {
            throw new ArgumentOutOfRangeException(nameof(length), "A block has 1 to 512 bytes.");
        }

        uint register = (function * FunctionRegisters) + BlockLength;
        SdioStatus status = WriteByte(0, register, (byte)length);
        if (status == SdioStatus.Done)
        {
            status = WriteByte(0, register + 1, (byte)(length >> 8));
        }

        if (status == SdioStatus.Done)
        {
            _blockLength[function] = length;
        }

        return status;
    }

    /// <summary>
    /// Reads what decides how many bytes go in a command: whether the card moves several
    /// blocks in one, and the longest block of a function, from the function's own tuples.
    /// </summary>
    /// <param name="function">The function, 1 to 7.</param>
    /// <exception cref="ArgumentOutOfRangeException">A card has functions 1 to 7.</exception>
    public SdioStatus ReadLimits(uint function)
    {
        if (function == 0 || function > HighestFunction)
        {
            throw new ArgumentOutOfRangeException(nameof(function), "A card has functions 1 to 7.");
        }

        SdioStatus status = ReadByte(0, CapabilitiesRegister, out byte capabilities);
        if (status != SdioStatus.Done)
        {
            return status;
        }

        Capabilities = capabilities;
        return ReadLongestBlock(function);
    }

    /// <summary>Reads consecutive bytes of a function, as many as asked, in as many commands as that takes.</summary>
    /// <param name="address">Where the first byte is in the function, 17 bits.</param>
    /// <param name="sameAddress">Every byte is read at <paramref name="address"/>, as from a queue, instead of each at the next.</param>
    public SdioStatus Read(uint function, uint address, Span<byte> data, bool sameAddress = false)
    {
        return Move(function, address, data, ReadOnlySpan<byte>.Empty, sameAddress);
    }

    /// <summary>Writes consecutive bytes of a function, as many as given, in as many commands as that takes.</summary>
    /// <param name="address">Where the first byte goes in the function, 17 bits.</param>
    /// <param name="sameAddress">Every byte is written at <paramref name="address"/>, as to a queue, instead of each at the next.</param>
    public SdioStatus Write(uint function, uint address, ReadOnlySpan<byte> data, bool sameAddress = false)
    {
        return Move(function, address, Span<byte>.Empty, data, sameAddress);
    }

    /// <summary>
    /// Tells the card to stop the command a function is in the middle of, after one that failed
    /// with data. Sent once: who needs it to go through asks again.
    /// </summary>
    /// <param name="function">The function, 1 to 7.</param>
    public SdioStatus Abort(uint function)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(function, HighestFunction);
        return Direct(Argument(0, AbortRegister) | WriteBit | function, out _, timesAgain: 0);
    }

    /// <summary>Turns a function on and waits for it to say it is ready.</summary>
    /// <returns>Null once it is, else what did not pass.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A card has functions 1 to 7.</exception>
    public string? EnableFunction(uint function)
    {
        if (function == 0 || function > HighestFunction)
        {
            throw new ArgumentOutOfRangeException(nameof(function), "A card has functions 1 to 7.");
        }

        byte bit = (byte)(1 << (int)function);
        SdioStatus status = ReadByte(0, FunctionEnable, out byte enabled);
        if (status == SdioStatus.Done)
        {
            status = WriteByte(0, FunctionEnable, (byte)(enabled | bit));
        }

        if (status != SdioStatus.Done)
        {
            return Failure($"function {function}'s switch", status);
        }

        byte readyBits = 0;
        for (uint waited = 0; waited <= EnableWaitMicroseconds; waited += EnableStepMicroseconds)
        {
            status = ReadByte(0, FunctionReady, out readyBits);
            if (status != SdioStatus.Done)
            {
                return Failure($"function {function}'s state", status);
            }

            if ((readyBits & bit) != 0)
            {
                return null;
            }

            _delay.Wait(EnableStepMicroseconds);
        }

        return $"function {function} never ready ({readyBits:X})";
    }

    /// <summary>The voltages a card is told: the usual window when the card offers it, else the highest it offers.</summary>
    private static uint ChooseVoltages(uint conditions)
    {
        uint usual = conditions & UsualVoltages;
        if (usual != 0)
        {
            return usual;
        }

        uint offered = conditions & StandardVoltages;
        for (int bit = 23; bit >= 8; bit--)
        {
            if ((offered & (1u << bit)) != 0)
            {
                return 1u << bit;
            }
        }

        return conditions & VoltageBits;
    }

    /// <summary>Reads the tuples of function 0 up to the one that names the maker.</summary>
    private SdioStatus ReadMaker()
    {
        uint pointer = 0;
        for (uint i = 0; i < 3; i++)
        {
            SdioStatus status = ReadByte(0, TuplesPointer + i, out byte part);
            if (status != SdioStatus.Done)
            {
                return status;
            }

            pointer |= (uint)part << (int)(8 * i);
        }

        // A pointer of 0 is a card with no tuples: it does not say who made it.
        if (pointer == 0)
        {
            return SdioStatus.Done;
        }

        Span<byte> maker = stackalloc byte[MakerTupleBytes];
        uint end = pointer + MostTupleBytes;
        while (pointer < end)
        {
            SdioStatus status = ReadByte(0, pointer++, out byte code);
            if (status != SdioStatus.Done)
            {
                return status;
            }

            if (code == LastTuple)
            {
                break;
            }

            // An empty tuple is its code alone.
            if (code == EmptyTuple)
            {
                continue;
            }

            status = ReadByte(0, pointer++, out byte length);
            if (status != SdioStatus.Done)
            {
                return status;
            }

            if (length == LastTuple)
            {
                break;
            }

            if (code != MakerTuple || length < MakerTupleBytes)
            {
                pointer += length;
                continue;
            }

            for (int i = 0; i < MakerTupleBytes; i++)
            {
                status = ReadByte(0, pointer + (uint)i, out maker[i]);
                if (status != SdioStatus.Done)
                {
                    return status;
                }
            }

            Vendor = (ushort)(maker[0] | (maker[1] << 8));
            Device = (ushort)(maker[2] | (maker[3] << 8));
            break;
        }

        return SdioStatus.Done;
    }

    /// <summary>The most bytes a command moves without blocks for a function: the controller's longest block, the function's, and 512.</summary>
    private int MostBytesOf(uint function)
    {
        // A function that does not say its longest block is given no more than its block length.
        uint own = _longestBlock[function] != 0 ? _longestBlock[function] : _blockLength[function];
        int most = Math.Min(_host.LongestBlock, MostBytes);
        return own != 0 ? Math.Min(most, (int)own) : most;
    }

    private SdioStatus Move(uint function, uint address, Span<byte> received, ReadOnlySpan<byte> sent, bool sameAddress)
    {
        bool writes = sent.Length > 0;
        int left = writes ? sent.Length : received.Length;
        int at = 0;
        uint flags = (writes ? WriteBit : 0) | (sameAddress ? 0 : IncrementAddress);
        int mostBytes = MostBytesOf(function);
        int block = (int)_blockLength[function];

        // Whole blocks first, when there is more than a command without blocks takes.
        if (MovesBlocks && block != 0 && left > mostBytes)
        {
            while (left >= block)
            {
                int blocks = Math.Min(left / block, MostBlocks);
                int length = blocks * block;
                uint argument = Argument(function, address) | flags | CountsBlocks | (uint)blocks;
                SdioStatus status = Extended(argument, writes, received, sent, at, length, block);
                if (status != SdioStatus.Done)
                {
                    return status;
                }

                left -= length;
                at += length;
                if (!sameAddress)
                {
                    address += (uint)length;
                }
            }
        }

        while (left > 0)
        {
            int length = Math.Min(left, mostBytes);
            uint argument = Argument(function, address) | flags | (uint)(length == MostBytes ? 0 : length);
            SdioStatus status = Extended(argument, writes, received, sent, at, length, length);
            if (status != SdioStatus.Done)
            {
                return status;
            }

            left -= length;
            at += length;
            if (!sameAddress)
            {
                address += (uint)length;
            }
        }

        return SdioStatus.Done;
    }

    private SdioStatus Extended(uint argument, bool writes, Span<byte> received, ReadOnlySpan<byte> sent, int at, int length, int blockLength)
    {
        SdioStatus status = writes
            ? _host.Write(ReadWriteExtended, argument, SdioAnswer.Checked, sent.Slice(at, length), blockLength, out uint answer)
            : _host.Read(ReadWriteExtended, argument, SdioAnswer.Checked, received.Slice(at, length), blockLength, out answer);
        if (status == SdioStatus.Done && (answer & RefusalFlags) != 0)
        {
            status = SdioStatus.Refused;
        }

        return Note(status);
    }

    /// <summary>Reads the tuples of a function up to the one that describes it, for its longest block.</summary>
    private SdioStatus ReadLongestBlock(uint function)
    {
        uint pointer = 0;
        for (uint i = 0; i < 3; i++)
        {
            SdioStatus status = ReadByte(0, (function * FunctionRegisters) + TuplesPointer + i, out byte part);
            if (status != SdioStatus.Done)
            {
                return status;
            }

            pointer |= (uint)part << (int)(8 * i);
        }

        if (pointer == 0)
        {
            return SdioStatus.Done;
        }

        uint end = pointer + MostTupleBytes;
        while (pointer < end)
        {
            SdioStatus status = ReadByte(0, pointer++, out byte code);
            if (status != SdioStatus.Done)
            {
                return status;
            }

            if (code == LastTuple)
            {
                break;
            }

            if (code == EmptyTuple)
            {
                continue;
            }

            status = ReadByte(0, pointer++, out byte length);
            if (status != SdioStatus.Done)
            {
                return status;
            }

            if (length == LastTuple)
            {
                break;
            }

            byte kind = 0;
            if (code == FunctionTuple && length > 0)
            {
                status = ReadByte(0, pointer, out kind);
                if (status != SdioStatus.Done)
                {
                    return status;
                }
            }

            // The tuple is taken at the lengths the watch's own kernel takes it at: 42 bytes,
            // or 28 from a card of the first specification or of the second with that fault.
            byte specification = (byte)(Revision >> SpecificationShift);
            bool whole = length >= (specification == Specification100 ? FunctionTupleBytes100 : FunctionTupleBytes)
                || (length == FunctionTupleBytes100 && specification == Specification110);
            if (code != FunctionTuple || kind != FunctionTupleKind || !whole)
            {
                pointer += length;
                continue;
            }

            status = ReadByte(0, pointer + LongestBlockAt, out byte low);
            byte high = 0;
            if (status == SdioStatus.Done)
            {
                status = ReadByte(0, pointer + LongestBlockAt + 1, out high);
            }

            if (status != SdioStatus.Done)
            {
                return status;
            }

            _longestBlock[function] = (uint)(low | (high << 8));
            break;
        }

        return SdioStatus.Done;
    }

    /// <summary>
    /// Sends the command that reads or writes one register, again when it was lost: the watch's
    /// controller now and then takes a command and never says it is done. A register is read or
    /// written with the same value, so one that had gone through is none the worse for it. A
    /// card that refuses has answered, and is not asked again.
    /// </summary>
    private SdioStatus Direct(uint argument, out uint answer, int timesAgain = TimesAgain)
    {
        SdioStatus status = _host.Send(ReadWriteDirect, argument, SdioAnswer.Checked, out answer);
        for (int again = 0; again < timesAgain && status != SdioStatus.Done; again++)
        {
            AskedAgain++;
            _delay.Wait(AgainMicroseconds);
            status = _host.Send(ReadWriteDirect, argument, SdioAnswer.Checked, out answer);
        }

        if (status == SdioStatus.Done && (answer & RefusalFlags) != 0)
        {
            status = SdioStatus.Refused;
        }

        return Note(status);
    }

    private static uint Argument(uint function, uint address)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(function, HighestFunction);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(address, AddressMask);
        return (function << FunctionShift) | (address << AddressShift);
    }

    private SdioStatus Note(SdioStatus status)
    {
        if (status != SdioStatus.Done)
        {
            LastFailure = status;
            FailureCount++;
        }

        return status;
    }

    private string Failure(string what, SdioStatus status)
    {
        Note(status);
        return $"the card failed {what} ({status})";
    }
}
