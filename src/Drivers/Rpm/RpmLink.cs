using System;
using System.Text;

namespace GlieseOS.Drivers.Rpm;

/// <summary>
/// The processor's line to the SW5100's RPM, the small processor that shares the SoC's voltages
/// out: they talk through two queues in a memory of the RPM's, and ring at each other's door.
/// Over it the RPM has a channel for requests, and this asks one thing there, that a line of
/// the power chip be turned on (<see cref="TurnOn"/>).
/// <para>
/// The watch's boot firmware talks to the RPM too. As it leaves it says so and waits for the
/// RPM to put the queues back to their start, which is what <see cref="Start"/> asks for before
/// it writes anything: on queues in use, the RPM would take old bytes for a message.
/// </para>
/// Thread context, one caller at a time. No interrupt is used: the queue is looked at.
/// </summary>
internal sealed class RpmLink
{
    /// <summary>The places of the shared memory and of the doorbell among the memory windows of the RPM's node.</summary>
    public const int MemoryResource = 0;
    public const int DoorbellResource = 1;

    /// <summary>The bytes of the shared memory.</summary>
    public const uint MemoryBytes = 0x4000;

    /// <summary>The doorbell's register, and the bit of it that is the RPM's.</summary>
    private const uint Doorbell = 0x08;
    private const uint RpmDoor = 1u << 0;

    // The table at the end of the memory that says where the queues are: "grt0", a count, then
    // three words a queue, its name ("ap2r" to the RPM, "r2ap" from it), its place, its length.
    private const uint TableBytes = 0x100;
    private const uint Table = MemoryBytes - TableBytes;
    private const uint TableMark = 0x67727430;
    private const uint LineBytes = 12;
    private const uint FirstLine = 8;
    private const uint MostLines = (TableBytes - FirstLine) / LineBytes;
    private const uint ToRpm = 0x61703272;
    private const uint FromRpm = 0x72326170;

    /// <summary>The least a queue holds for a request to fit in it.</summary>
    private const uint LeastQueue = 0x80;

    // The link's messages: a kind, a channel, then a word that depends on the kind.
    private const uint HeaderBytes = 8;
    private const uint Version = 0;
    private const uint VersionTaken = 1;
    private const uint Open = 2;
    private const uint Close = 3;
    private const uint OpenTaken = 4;
    private const uint Buffers = 5;
    private const uint BufferDone = 6;
    private const uint BufferAsked = 7;
    private const uint BufferAnswered = 8;
    private const uint Data = 9;
    private const uint CloseTaken = 11;
    private const uint DataContinued = 12;
    private const uint RingWhenRead = 13;
    private const uint BufferDoneKept = 14;
    private const uint Signals = 15;

    /// <summary>The header of data: that of a message, the bytes that follow and the bytes still to come.</summary>
    private const uint DataHeaderBytes = 16;

    /// <summary>The version of the link both sides speak, with none of its options.</summary>
    private const uint FirstVersion = 1;
    private const uint NoOptions = 0;
    private const int MostVersionTries = 3;

    /// <summary>The RPM's channel for requests, and the number this side gives it.</summary>
    private const string Requests = "rpm_requests";
    private const uint OwnChannel = 1;
    private const uint NoChannel = uint.MaxValue;

    /// <summary>The longest name of a channel, its closing zero included.</summary>
    private const uint MostNameBytes = 32;

    // A request: "req", its length, a number, for when it is, what it is about, then what is set.
    private const uint RequestMark = 0x00716572;
    private const uint MarkAndLengthBytes = 8;
    private const uint AboutBytes = 20;
    private const uint FirstRequest = 2;
    private const uint WhileActive = 0;
    private const uint LowDropoutLine = 0x616F646C;

    // What is set of a line, each a name, a length of four and a value: on ("swen"), its voltage
    // in microvolts ("uv") and its mode ("lsmd"), of which 7 is the one for a full load.
    private const uint SwitchedOn = 0x6E657773;
    private const uint Microvolts = 0x00007675;
    private const uint Mode = 0x646D736C;
    private const uint FullLoad = 7;
    private const uint SettingBytes = 12;
    private const uint WordBytes = 4;

    // An answer: "req", its length, "msg#", four, the request's number; then what was wrong, if
    // anything was, as a name, a length and a text.
    private const int AnswerWords = 5;
    private const int AnswerLength = 1;
    private const int AnswerNumber = 4;
    private const uint GoodAnswerLength = 12;
    private const int FaultText = 7;
    private const int MostAnswerWords = 32;

    /// <summary>How often the queue is looked at, and how long the RPM is given for each answer, and to speak without being asked.</summary>
    private const uint LookMicroseconds = 50;
    private const uint AnswerMicroseconds = 500000;
    private const uint UnaskedMicroseconds = 50000;

    private readonly IRegisters _memory;
    private readonly IRegisters _doorbell;
    private readonly IDelay _delay;
    private readonly IDriverLog _log;

    private RpmQueue? _out;
    private RpmQueue? _in;

    // What the RPM said so far.
    private bool _versionTaken;
    private bool _versionSaid;
    private int _versionTries;
    private uint _theirChannel = NoChannel;
    private bool _channelTaken;
    private uint _answered;
    private string? _refusal;

    private readonly uint[] _answer = new uint[MostAnswerWords];
    private int _answerWords;

    private uint _nextRequest = FirstRequest;

    public RpmLink(IRegisters memory, IRegisters doorbell, IDelay delay, IDriverLog log)
    {
        _memory = memory;
        _doorbell = doorbell;
        _delay = delay;
        _log = log;
    }

    /// <summary>Whether the channel for requests is open.</summary>
    public bool IsOpen { get; private set; }

    /// <summary>Finds the queues, agrees on the link's version with the RPM and opens its channel for requests.</summary>
    /// <returns>Null once a request can be made; else what stopped it.</returns>
    public string? Start()
    {
        string? failure = FindQueues();
        if (failure is not null)
        {
            return failure;
        }

        _log.Stage("rpm: saying which version");
        failure = Say(Version, FirstVersion, NoOptions) ?? Await(() => _versionTaken, AnswerMicroseconds, "version");
        if (failure is not null)
        {
            return failure;
        }

        // The RPM says its own version too, and then opens its channels by itself. Whether it
        // waits to be asked is not known: past a moment, it is asked.
        failure = Listen(() => _versionSaid && _theirChannel != NoChannel, UnaskedMicroseconds, out _);
        if (failure is not null)
        {
            return failure;
        }

        _log.Stage($"rpm: opening {Requests}, version {(_versionSaid ? "said" : "not said")}, {(_theirChannel == NoChannel ? "not open yet" : "open there")}");
        failure = SayName(Open, OwnChannel, Requests) ?? Await(() => _channelTaken && _theirChannel != NoChannel, AnswerMicroseconds, "channel");
        if (failure is not null)
        {
            return failure;
        }

        IsOpen = true;
        _log.Stage($"rpm: channel open, number {_theirChannel} there");
        return null;
    }

    /// <summary>Has a line of the power chip turned on, for a full load.</summary>
    /// <returns>Null once the RPM said it did; else what it said, or that it said nothing.</returns>
    public string? TurnOn(RpmSupply supply)
    {
        if (!IsOpen)
        {
            return "no channel";
        }

        uint number = _nextRequest++;
        const uint settings = 3 * SettingBytes;
        uint[] request =
        [
            RequestMark, AboutBytes + settings,
            number, WhileActive, LowDropoutLine, supply.Line, settings,
            SwitchedOn, WordBytes, 1,
            Microvolts, WordBytes, supply.Millivolts * 1000,
            Mode, WordBytes, FullLoad,
        ];
        uint bytes = (uint)request.Length * WordBytes;
        _answered = 0;
        _refusal = null;
        return Send([Data | (OwnChannel << 16), 0, bytes, 0, .. request])
            ?? Await(() => _answered == number, AnswerMicroseconds, "request")
            ?? _refusal;
    }

    /// <summary>Reads where the queues are, and that both are at their start.</summary>
    private string? FindQueues()
    {
        _log.Stage("rpm: reading the shared memory");
        uint mark = _memory.Read32(Table);
        if (mark != TableMark)
        {
            return $"no table of queues ({mark:X8})";
        }

        uint lines = _memory.Read32(Table + WordBytes);
        if (lines > MostLines)
        {
            return $"table of {lines} queues";
        }

        for (uint i = 0; i < lines; i++)
        {
            uint line = Table + FirstLine + (i * LineBytes);
            uint name = _memory.Read32(line);
            if (name is not (ToRpm or FromRpm))
            {
                continue;
            }

            uint offset = _memory.Read32(line + WordBytes);
            uint length = _memory.Read32(line + (2 * WordBytes));
            if (offset % WordBytes != 0 || length % RpmQueue.Alignment != 0 || length is < LeastQueue or > Table || offset > Table - RpmQueue.RingPlace - length)
            {
                return $"queue at {offset:X} of {length:X} bytes";
            }

            RpmQueue queue = new(_memory, offset, length);
            if (name == ToRpm)
            {
                _out = queue;
            }
            else
            {
                _in = queue;
            }
        }

        if (_out is null || _in is null)
        {
            return $"no queue {(_out is null ? "to" : "from")} the RPM";
        }

        // The RPM may have said something since it put them back: only the writer of its own
        // queue may have moved.
        string places = $"{_out.Reader:X} {_out.Writer:X}, {_in.Reader:X} {_in.Writer:X}";
        _log.Stage($"rpm: queues of {_out.Length:X} and {_in.Length:X}, at {places}");
        return _out.Reader == 0 && _out.Writer == 0 && _in.Reader == 0 ? null : $"queues in use ({places})";
    }

    /// <summary>Waits for something the RPM is to say.</summary>
    private string? Await(Func<bool> said, uint microseconds, string what)
    {
        string? failure = Listen(said, microseconds, out bool heard);
        return failure ?? (heard ? null : $"no answer to the {what}");
    }

    /// <summary>Takes what the RPM says until it said something, or for so long.</summary>
    private string? Listen(Func<bool> said, uint microseconds, out bool heard)
    {
        heard = false;
        for (uint waited = 0; ; waited += LookMicroseconds)
        {
            string? failure = TakeMessages();
            if (failure is not null)
            {
                return failure;
            }

            heard = said();
            if (heard || waited >= microseconds)
            {
                return null;
            }

            _delay.Wait(LookMicroseconds);
        }
    }

    /// <summary>Takes the messages the queue from the RPM holds whole.</summary>
    private string? TakeMessages()
    {
        RpmQueue queue = _in!;
        uint reader = queue.Reader;
        while (true)
        {
            uint writer = queue.Writer;
            if (!queue.IsPlace(reader) || !queue.IsPlace(writer))
            {
                return $"queue from the RPM at {reader:X} {writer:X}";
            }

            uint waiting = queue.Between(reader, writer);
            if (waiting < HeaderBytes)
            {
                return null;
            }

            uint head = queue.ReadWord(reader);
            uint word = queue.ReadWord(queue.After(reader, WordBytes));
            uint kind = head & 0xFFFF;
            uint channel = head >> 16;
            uint? length = LengthOf(queue, reader, kind, word, waiting);
            if (length is not uint bytes || bytes > queue.Length)
            {
                return $"message {kind} not understood ({head:X8} {word:X8})";
            }

            if (bytes > waiting)
            {
                // The rest of it is still being written.
                return null;
            }

            string? failure = Take(queue, reader, kind, channel, word);
            if (failure is not null)
            {
                return failure;
            }

            reader = queue.After(reader, bytes);
            queue.Reader = reader;
        }
    }

    /// <summary>The bytes a message takes in the queue, null for a kind that is not known.</summary>
    private static uint? LengthOf(RpmQueue queue, uint place, uint kind, uint word, uint waiting)
    {
        switch (kind)
        {
            case Version or VersionTaken or Close or CloseTaken or OpenTaken or BufferDone or BufferAsked or BufferAnswered or RingWhenRead or BufferDoneKept or Signals:
                return HeaderBytes;
            case Open:
                return word is 0 or > MostNameBytes ? null : HeaderBytes + Filled(word);
            case Buffers:
                return word > queue.Length / HeaderBytes ? null : HeaderBytes + (word * HeaderBytes);
            case Data or DataContinued:
                if (waiting < DataHeaderBytes)
                {
                    return DataHeaderBytes;
                }

                uint bytes = queue.ReadWord(queue.After(place, HeaderBytes));
                return bytes > queue.Length ? null : Filled(DataHeaderBytes + bytes);
            default:
                return null;
        }
    }

    /// <summary>Does what a message asks, or notes what it says.</summary>
    private string? Take(RpmQueue queue, uint place, uint kind, uint channel, uint word)
    {
        switch (kind)
        {
            case Version:
                _versionSaid = true;
                return Say(VersionTaken, FirstVersion, NoOptions);
            case VersionTaken when channel != FirstVersion:
                return $"version {channel} asked for";
            case VersionTaken when word != NoOptions:
                // It took the version with options this side did not name: said again without.
                return ++_versionTries < MostVersionTries ? Say(Version, FirstVersion, NoOptions) : $"options {word:X} asked for";
            case VersionTaken:
                _versionTaken = true;
                return null;
            case Open:
                // Every channel it opens is taken, as the watch's own system does: it has others.
                if (NameAt(queue, queue.After(place, HeaderBytes), word) == Requests)
                {
                    _theirChannel = channel;
                }

                return Say(OpenTaken, channel, 0);
            case OpenTaken:
                _channelTaken |= channel == OwnChannel;
                return null;
            case Close:
                if (channel == _theirChannel)
                {
                    IsOpen = false;
                    return $"{Requests} closed by the RPM";
                }

                return Say(CloseTaken, channel, 0);
            case Data or DataContinued when channel == _theirChannel:
                TakeAnswer(queue, place, kind);
                return null;
            case RingWhenRead:
                Ring();
                return null;
            default:
                // Buffers are for a link of another kind, and signals for a modem's.
                return null;
        }
    }

    /// <summary>Takes a part of an answer, and reads it once it is whole.</summary>
    private void TakeAnswer(RpmQueue queue, uint place, uint kind)
    {
        uint bytes = queue.ReadWord(queue.After(place, HeaderBytes));
        uint left = queue.ReadWord(queue.After(place, HeaderBytes + WordBytes));
        if (kind == Data)
        {
            _answerWords = 0;
        }

        for (uint i = 0; i < bytes && _answerWords < MostAnswerWords; i += WordBytes)
        {
            _answer[_answerWords++] = queue.ReadWord(queue.After(place, DataHeaderBytes + i));
        }

        if (left != 0 || _answerWords < AnswerWords || _answer[0] != RequestMark)
        {
            return;
        }

        _answered = _answer[AnswerNumber];
        _refusal = _answer[AnswerLength] == GoodAnswerLength ? null : $"refused: {FaultOf()}";
    }

    /// <summary>What an answer says was wrong, as text.</summary>
    private string FaultOf()
    {
        StringBuilder text = new();
        for (int i = FaultText; i < _answerWords; i++)
        {
            for (int shift = 0; shift < 32; shift += 8)
            {
                char letter = (char)((_answer[i] >> shift) & 0xFF);
                if (letter is >= ' ' and <= '~')
                {
                    text.Append(letter);
                }
            }
        }

        return text.Length == 0 ? $"{_answer[AnswerLength]:X}" : text.ToString();
    }

    private string? Say(uint kind, uint channel, uint word)
    {
        return Send([kind | (channel << 16), word]);
    }

    /// <summary>Sends a message that ends with a name, a zero after it.</summary>
    private string? SayName(uint kind, uint channel, string name)
    {
        uint bytes = (uint)name.Length + 1;
        uint[] message = new uint[(HeaderBytes + Filled(bytes)) / WordBytes];
        message[0] = kind | (channel << 16);
        message[1] = bytes;
        for (int i = 0; i < name.Length; i++)
        {
            message[(HeaderBytes / WordBytes) + (i / 4)] |= (uint)name[i] << (8 * (i % 4));
        }

        return Send(message);
    }

    private static string NameAt(RpmQueue queue, uint place, uint bytes)
    {
        StringBuilder name = new();
        for (uint i = 0; i < bytes; i++)
        {
            uint letter = (queue.ReadWord(queue.After(place, i - (i % WordBytes))) >> (int)(8 * (i % WordBytes))) & 0xFF;
            if (letter == 0)
            {
                break;
            }

            name.Append((char)letter);
        }

        return name.ToString();
    }

    /// <summary>Puts a message in the queue to the RPM, whole words, and rings.</summary>
    private string? Send(ReadOnlySpan<uint> message)
    {
        RpmQueue queue = _out!;
        uint bytes = Filled((uint)message.Length * WordBytes);
        uint writer = queue.Writer;
        for (uint waited = 0; ; waited += LookMicroseconds)
        {
            uint reader = queue.Reader;
            if (!queue.IsPlace(reader) || !queue.IsPlace(writer))
            {
                return $"queue to the RPM at {reader:X} {writer:X}";
            }

            // One that is filled whole reads as empty.
            if (queue.Length - queue.Between(reader, writer) > bytes)
            {
                break;
            }

            if (waited >= AnswerMicroseconds)
            {
                return "queue to the RPM full";
            }

            _delay.Wait(LookMicroseconds);
        }

        for (uint i = 0; i < bytes; i += WordBytes)
        {
            uint word = i / WordBytes;
            queue.WriteWord(queue.After(writer, i), word < message.Length ? message[(int)word] : 0);
        }

        queue.Writer = queue.After(writer, bytes);
        Ring();
        return null;
    }

    /// <summary>Rings at the RPM's door, once what was written is in its memory: the read waits for it.</summary>
    private void Ring()
    {
        _ = _out!.Writer;
        _doorbell.Write32(Doorbell, RpmDoor);
    }

    /// <summary>A length filled up to what a message ends on.</summary>
    private static uint Filled(uint bytes)
    {
        return (bytes + RpmQueue.Alignment - 1) / RpmQueue.Alignment * RpmQueue.Alignment;
    }
}
