using System;
using System.Collections.Generic;
using GlieseOS.Drivers.Sdio;

namespace GlieseOS.Drivers.Wifi;

/// <summary>
/// The frames the chip's firmware and the host send each other through the card's second
/// function. A frame starts with its length, twice (the second time complemented), then
/// eight bytes that say which of the two it is in its sender's count, what it carries (a
/// control message, an event, data), where what it carries starts, and up to which frame of
/// the host's count the firmware will take frames.
/// <para>
/// Nothing here waits for an interrupt: the chip's SDIO block is asked what it signals, and
/// frames are read when it says there are some. A control message is kept for whoever
/// asked the question. A frame of the event kind or of the data kind carries a network
/// packet from the firmware, and is kept as one: an event of the firmware's is such a
/// packet, of a type of its own, and comes in a frame of either kind. A network packet for
/// the firmware to send goes out in a frame of the data kind.
/// </para>
/// <para>
/// The firmware puts frames that are ready together into one group: a frame of a kind of
/// its own that lists a length for each, then one frame of that kind that holds them all,
/// each with its own headers. The frames of a group are taken as if each had come alone.
/// The watch's firmware sent the link of a join that way on three tries of four, and a
/// driver that dropped groups never saw that link. A frame of any other kind is read, so
/// that the queue moves, and dropped: the kind and the length of the first few are kept.
/// </para>
/// </summary>
internal sealed class BcmFrames
{
    /// <summary>The lengths of a frame's two headers together, and how much is read to find out what a frame is.</summary>
    public const int HeaderLength = 12;
    private const int FirstRead = 256;

    /// <summary>The length of function 2's blocks, the multiple small frames are filled up to, and the one every length is.</summary>
    private const int BlockLength = (int)Bcm4381Loader.FrameBlockLength;
    private const int SmallMultiple = 32;
    private const int LengthMultiple = 4;

    /// <summary>The longest control message taken, with its frame, and the longest frame of another kind.</summary>
    private const int LongestControl = 8192 + 16 + 2048;
    private const int LongestOther = 2048;

    /// <summary>Where frames are read and written in function 2: the window's start, with the flag for 32-bit accesses.</summary>
    private const uint FrameAddress = 0x8000;

    /// <summary>The eight bytes after the lengths: the count, the kind (3:0), the offset of what is carried, and the last count taken.</summary>
    private const int CountAt = 4;
    private const int KindAt = 5;
    private const int OffsetAt = 7;
    private const int LastTakenAt = 9;
    private const byte KindBits = 0x0F;
    private const byte ControlKind = 0;
    private const byte EventKind = 1;
    private const byte DataKind = 2;

    /// <summary>
    /// The kind of the two frames of a group, and the bit beside the kind that marks the
    /// first of them, the list of lengths. Each length is two bytes and counts a frame's
    /// room in the group, the first one's with the group's own headers.
    /// </summary>
    private const byte GroupKind = 3;
    private const byte GroupList = 0x80;
    private const int ListEntry = 2;

    /// <summary>How many more times a group that does not check is asked for, as the watch's own kernel asks.</summary>
    private const int GroupRetries = 3;

    /// <summary>The longest a group can be: it says its own length, as any frame does, in sixteen bits.</summary>
    private const int LongestGroup = 0xFFFF;

    /// <summary>The first frames dropped whose kind and length are kept.</summary>
    private const int MostDroppedSaid = 3;

    /// <summary>A last count further than this ahead of the host's own is not believed.</summary>
    private const byte FurthestAhead = 0x70;

    /// <summary>The frames the firmware takes before it has said how many.</summary>
    private const byte TakenAtStart = 4;

    /// <summary>The SDIO block's registers: what it signals, the word the firmware left, and where reading it is acknowledged.</summary>
    private const uint Signals = 0x020;
    private const uint MailboxToChip = 0x040;
    private const uint MailboxDataFromChip = 0x04C;

    /// <summary>The signals: the flow of frames changed, frames wait, and the firmware left a word.</summary>
    private const uint FlowChanged = 1u << 5;
    private const uint FramesWait = 1u << 6;
    private const uint WordLeft = 1u << 7;

    /// <summary>What is written to acknowledge the word, and to ask for a frame again.</summary>
    private const uint WordRead = 1u << 1;
    private const uint SendAgain = 1u << 0;

    /// <summary>The word's bits: a frame asked for again is ready, the chip and the firmware are ready, the firmware stopped; and the version of the frames in 23:16.</summary>
    private const uint AgainReady = 0x01;
    private const uint ChipReady = 0x02;
    private const uint FirmwareReady = 0x08;
    private const uint FirmwareStopped = 0x10;
    private const int VersionShift = 16;
    private const uint VersionBits = 0xFF;

    /// <summary>Function 1's registers that end a frame half moved, and count what is left of it.</summary>
    private const uint FrameControl = 0x1000D;
    private const uint WriteLeftLow = 0x10019;
    private const uint WriteLeftHigh = 0x1001A;
    private const uint ReadLeftLow = 0x1001B;
    private const uint ReadLeftHigh = 0x1001C;
    private const byte EndRead = 0x01;
    private const byte EndWrite = 0x02;

    /// <summary>How many more times a frame that did not go through is written.</summary>
    private const int SendRetries = 2;

    /// <summary>How many times what is left of a frame is asked for, and how many frames are read in one go.</summary>
    private const int WriteLeftReads = 3;
    private const int ReadLeftReads = 0xFFFF;
    private const int FramesAtOnce = 50;

    /// <summary>No more packets than this wait to be taken: past it the oldest is given up.</summary>
    private const int MostPacketsKept = 64;

    private readonly SdioCard _card;
    private readonly BcmBackplane _bus;
    private readonly uint _registers;
    private readonly uint _asked;
    private readonly byte[] _first = new byte[FirstRead];
    private readonly List<byte[]> _packets = [];

    private byte _sent;
    private byte _lastTaken = TakenAtStart;
    private bool _awaitingAgain;
    private bool _framesLeft;
    private byte[]? _control;
    private int[]? _groupLengths;
    private int _groupFailures;

    /// <param name="registers">Where the chip's SDIO block has its registers.</param>
    /// <param name="asked">The signals of that block the host asked for: no other is looked at.</param>
    public BcmFrames(SdioCard card, BcmBackplane bus, uint registers, uint asked)
    {
        _card = card;
        _bus = bus;
        _registers = registers;
        _asked = asked;
    }

    /// <summary>The words the firmware left so far, or-ed together, and the version of the frames it said it speaks.</summary>
    public uint MailboxWords { get; private set; }

    public uint FirmwareProtocol { get; private set; }

    /// <summary>Whether the firmware said it is ready, and whether it said it stopped.</summary>
    public bool FirmwareIsReady => (MailboxWords & (ChipReady | FirmwareReady)) != 0;

    public bool FirmwareHasStopped => (MailboxWords & FirmwareStopped) != 0;

    /// <summary>What the chip signalled so far, or-ed together.</summary>
    public uint SignalsSeen { get; private set; }

    /// <summary>The frames sent and read, the ones read that carried a packet, the ones of a kind that is dropped, and the ones that did not check.</summary>
    public int Sent { get; private set; }

    public int Read { get; private set; }

    public int Packets { get; private set; }

    public int Dropped { get; private set; }

    /// <summary>The byte that holds the kind and the length, both in hexadecimal, of the first frames dropped: "F:40 F:40".</summary>
    public string DroppedSaid { get; private set; } = string.Empty;

    /// <summary>The groups read whole, the frames taken out of them, and the lists and groups that did not check.</summary>
    public int Groups { get; private set; }

    public int GroupFrames { get; private set; }

    public int GroupsBad { get; private set; }

    /// <summary>What the last list or group that did not check had wrong; empty when none did.</summary>
    public string GroupFault { get; private set; } = string.Empty;

    /// <summary>How many frames the last group read held, and how long that group said it was.</summary>
    public int LastGroupFrames { get; private set; }

    public int LastGroupLength { get; private set; }

    /// <summary>The packets given up because nobody took them.</summary>
    public int PacketsGivenUp { get; private set; }

    /// <summary>The frames of the event kind or of the data kind that carried nothing: no packet, as the watch's own kernel takes them.</summary>
    public int Empty { get; private set; }

    /// <summary>How many times a frame did not go through when it was written.</summary>
    public int Resent { get; private set; }

    public int Bad { get; private set; }

    /// <summary>How the last frame that did not come through failed.</summary>
    public SdioStatus LastLoss { get; private set; }

    /// <summary>How many times a register of the chip's SDIO block could not be read or written.</summary>
    public int RegisterFailures { get; private set; }

    /// <summary>Whether the firmware takes a control message now.</summary>
    public bool CanSend
    {
        get
        {
            byte room = (byte)(_lastTaken - _sent);
            return room != 0 && (room & 0x80) == 0;
        }
    }

    /// <summary>Whether the firmware takes a network packet now: it keeps one frame of what it takes for control messages.</summary>
    public bool CanSendData
    {
        get
        {
            byte room = (byte)(_lastTaken - _sent);
            return room > 1 && (room & 0x80) == 0;
        }
    }

    /// <summary>Sends a control message in a frame of its own.</summary>
    public SdioStatus SendControl(ReadOnlySpan<byte> message)
    {
        return Send(ControlKind, message);
    }

    /// <summary>Sends a network packet in a frame of its own.</summary>
    /// <param name="content">The four bytes that come before a packet, then the packet (<see cref="BcmPacket.ToSend"/>).</param>
    public SdioStatus SendData(ReadOnlySpan<byte> content)
    {
        return Send(DataKind, content);
    }

    /// <summary>Sends what a frame carries in a frame of the kind told.</summary>
    private SdioStatus Send(byte kind, ReadOnlySpan<byte> message)
    {
        int length = HeaderLength + message.Length;

        // What goes out is filled up: to whole blocks when it is longer than one, else to
        // the multiple small frames have. The frame's own length is not.
        int sent = length;
        if (sent > BlockLength)
        {
            int more = BlockLength - (sent % BlockLength);
            if (more < BlockLength)
            {
                sent += more;
            }
        }
        else if (sent % SmallMultiple != 0)
        {
            sent += SmallMultiple - (sent % SmallMultiple);
        }

        sent = (sent + LengthMultiple - 1) & ~(LengthMultiple - 1);
        byte[] frame = new byte[sent];
        frame[0] = (byte)length;
        frame[1] = (byte)(length >> 8);
        frame[2] = (byte)~length;
        frame[3] = (byte)(~length >> 8);
        frame[CountAt] = _sent;
        frame[KindAt] = kind;
        frame[OffsetAt] = HeaderLength;
        message.CopyTo(frame.AsSpan(HeaderLength));

        // A frame is written with the address going up, as the watch's own kernel writes it,
        // and read at one address. One that does not go through is ended and written again,
        // twice at most.
        SdioStatus status = SdioStatus.Done;
        for (int attempt = 0; attempt <= SendRetries; attempt++)
        {
            status = _card.Write(Bcm4381Loader.FrameFunction, FrameAddress, frame);
            if (status == SdioStatus.Done)
            {
                break;
            }

            // The command is stopped and the chip told the frame ends there.
            Resent++;
            _card.Abort(Bcm4381Loader.FrameFunction);
            _card.WriteByte(BcmBackplane.Function, FrameControl, EndWrite);
            for (int i = 0; i < WriteLeftReads; i++)
            {
                _card.ReadByte(BcmBackplane.Function, WriteLeftHigh, out byte high);
                _card.ReadByte(BcmBackplane.Function, WriteLeftLow, out byte low);
                if (high == 0 && low == 0)
                {
                    break;
                }
            }
        }

        if (status != SdioStatus.Done)
        {
            return status;
        }

        _sent++;
        Sent++;
        return SdioStatus.Done;
    }

    /// <summary>The control message read last and not taken yet; null when there is none.</summary>
    public byte[]? TakeControl()
    {
        byte[]? control = _control;
        _control = null;
        return control;
    }

    /// <summary>The oldest packet read and not taken yet, as its frame carried it, the four bytes before the packet first; null when there is none.</summary>
    public byte[]? TakePacket()
    {
        if (_packets.Count == 0)
        {
            return null;
        }

        byte[] content = _packets[0];
        _packets.RemoveAt(0);
        return content;
    }

    /// <summary>Asks the chip what it signals, acknowledges it, and reads the frames it says wait.</summary>
    /// <returns>
    /// Other than done only when a frame that failed could not be ended. A register of the
    /// chip's SDIO block that could not be read or written is counted and taken as saying
    /// nothing, as the watch's own kernel takes it: the next asking finds what it missed.
    /// </returns>
    public SdioStatus Poll()
    {
        if (Register(_bus.Read32(_registers + Signals, out uint signals)) != SdioStatus.Done)
        {
            signals = 0;
        }

        signals &= _asked;
        if (signals == 0)
        {
            // Frames the last pass left in the queue are read without a new signal.
            return _framesLeft ? ReadFrames() : SdioStatus.Done;
        }

        SignalsSeen |= signals;
        Register(_bus.Write32(_registers + Signals, signals));

        // A change of flow is acknowledged by itself, and the signals read again: another
        // may have crossed the first acknowledgement.
        if ((signals & FlowChanged) != 0)
        {
            signals &= ~FlowChanged;
            Register(_bus.Write32(_registers + Signals, FlowChanged));
            if (Register(_bus.Read32(_registers + Signals, out uint again)) == SdioStatus.Done)
            {
                signals |= again & _asked;
            }
        }

        if ((signals & WordLeft) != 0 && Register(_bus.Read32(_registers + MailboxDataFromChip, out uint word)) == SdioStatus.Done)
        {
            Register(_bus.Write32(_registers + MailboxToChip, WordRead));
            MailboxWords |= word;
            if ((word & (ChipReady | FirmwareReady)) != 0)
            {
                FirmwareProtocol = (word >> VersionShift) & VersionBits;
            }

            if ((word & AgainReady) != 0)
            {
                _awaitingAgain = false;
                signals |= FramesWait;
            }
        }

        return (signals & FramesWait) != 0 || _framesLeft ? ReadFrames() : SdioStatus.Done;
    }

    private SdioStatus Register(SdioStatus status)
    {
        if (status != SdioStatus.Done)
        {
            RegisterFailures++;
        }

        return status;
    }

    /// <summary>Reads frames until the queue says it is empty, a frame is asked for again, or a pass has read its fill.</summary>
    /// <returns>How the chip's registers answered: a frame that does not come through is counted and asked for again, not returned.</returns>
    private SdioStatus ReadFrames()
    {
        _framesLeft = true;
        for (int i = 0; i < FramesAtOnce && !_awaitingAgain; i++)
        {
            SdioStatus status = _card.Read(Bcm4381Loader.FrameFunction, FrameAddress, _first, sameAddress: true);
            if (status != SdioStatus.Done)
            {
                Lost(status);
                status = Fail(stop: true, again: true);
                if (status != SdioStatus.Done)
                {
                    return status;
                }

                continue;
            }

            int length = _first[0] | (_first[1] << 8);
            int check = _first[2] | (_first[3] << 8);
            if ((length | check) == 0)
            {
                _framesLeft = false;
                return SdioStatus.Done;
            }

            if (((length ^ check) & 0xFFFF) != 0xFFFF)
            {
                Bad++;
                status = Fail(stop: false, again: false);
                if (status != SdioStatus.Done)
                {
                    return status;
                }

                continue;
            }

            if (length < HeaderLength)
            {
                continue;
            }

            int offset = _first[OffsetAt];
            if (offset < HeaderLength || offset > length)
            {
                Bad++;
                status = Fail(stop: false, again: false);
                if (status != SdioStatus.Done)
                {
                    return status;
                }

                continue;
            }

            byte lastTaken = _first[LastTakenAt];
            if ((byte)(lastTaken - _sent) <= FurthestAhead)
            {
                _lastTaken = lastTaken;
            }

            Read++;
            bool isControl = (_first[KindAt] & KindBits) == ControlKind;
            status = isControl ? ReadControl(length, offset) : ReadOther(length, offset);
            if (status != SdioStatus.Done)
            {
                return status;
            }
        }

        return SdioStatus.Done;
    }

    /// <summary>Reads what the first read left of a control message, and keeps the message.</summary>
    private SdioStatus ReadControl(int length, int offset)
    {
        byte[] frame = _first;
        if (length > FirstRead)
        {
            // What is left is filled up as what is sent is.
            int left = length - FirstRead;
            if (left > BlockLength)
            {
                int more = BlockLength - (left % BlockLength);
                if (more < BlockLength && length + more < LongestControl)
                {
                    left += more;
                }
            }
            else if (left % SmallMultiple != 0)
            {
                left += SmallMultiple - (left % SmallMultiple);
            }

            left = (left + LengthMultiple - 1) & ~(LengthMultiple - 1);
            if (left + FirstRead > LongestControl || length - offset > LongestControl)
            {
                Bad++;
                return Fail(stop: false, again: false);
            }

            frame = new byte[FirstRead + left];
            _first.CopyTo(frame, 0);
            SdioStatus status = _card.Read(Bcm4381Loader.FrameFunction, FrameAddress, frame.AsSpan(FirstRead, left), sameAddress: true);
            if (status != SdioStatus.Done)
            {
                Lost(status);
                return Fail(stop: true, again: true);
            }
        }

        _control = frame.AsSpan(offset, length - offset).ToArray();
        return SdioStatus.Done;
    }

    /// <summary>
    /// Reads what the first read left of a frame that is no control message. What a frame
    /// of the event kind or of the data kind carries is kept, the two frames of a group are
    /// taken apart; anything else is read to take it out of the queue.
    /// </summary>
    private SdioStatus ReadOther(int length, int offset)
    {
        int kind = _first[KindAt] & KindBits;
        bool isEvent = kind == EventKind;
        bool isGroup = kind == GroupKind && (_first[KindAt] & GroupList) == 0;
        int[]? listed = null;
        int left = length > FirstRead ? length - FirstRead : 0;
        if (isGroup)
        {
            // A group is read with the length its list gave it, in whole blocks, as the
            // watch's own kernel reads it: what the group says of its own length is only
            // checked. One that has no list that checked is ended where it is.
            listed = _groupLengths;
            _groupLengths = null;
            if (listed is null)
            {
                BadGroup("no list");
            }

            // A group whose list did not check was counted with its list.
            if (listed is not { Length: > 0 })
            {
                return Fail(stop: false, again: false);
            }

            left = Math.Max(0, Blocks(Total(listed)) - FirstRead);
        }
        else
        {
            int more = BlockLength - (left % BlockLength);
            if (more < BlockLength && left + more + FirstRead < LongestOther)
            {
                left += more;
            }

            left = (left + LengthMultiple - 1) & ~(LengthMultiple - 1);
            if (left + FirstRead > LongestOther)
            {
                Bad++;
                return Fail(stop: false, again: false);
            }
        }

        byte[] frame = _first;
        if (left != 0)
        {
            frame = new byte[FirstRead + left];
            _first.CopyTo(frame, 0);
            SdioStatus status = _card.Read(Bcm4381Loader.FrameFunction, FrameAddress, frame.AsSpan(FirstRead, left), sameAddress: true);
            if (status != SdioStatus.Done)
            {
                // An event is asked for again; data is not. A group that came with a list
                // that checked is, a few times, as one that does not check.
                Lost(status);
                return listed is not null ? AskGroupAgain(listed) : Fail(stop: true, again: isEvent);
            }
        }

        if (kind == GroupKind)
        {
            return listed is not null ? TakeGroup(frame, length, offset, listed) : TakeList(frame, length);
        }

        if (!isEvent && kind != DataKind)
        {
            Dropped++;
            if (Dropped <= MostDroppedSaid)
            {
                DroppedSaid = $"{DroppedSaid}{(DroppedSaid.Length == 0 ? string.Empty : " ")}{_first[KindAt]:X}:{length:X}";
            }

            return SdioStatus.Done;
        }

        Take(frame, 0, length, offset);
        return SdioStatus.Done;
    }

    /// <summary>Keeps what a frame of the event kind or of the data kind carries.</summary>
    /// <param name="start">Where the frame starts in what was read.</param>
    /// <param name="length">The frame's own length.</param>
    /// <param name="offset">Where what it carries starts in it.</param>
    private void Take(byte[] read, int start, int length, int offset)
    {
        // A frame with nothing after its header is no packet: the watch's own kernel
        // lets it go before it looks for one in it.
        if (length == offset)
        {
            Empty++;
            return;
        }

        Packets++;
        if (_packets.Count == MostPacketsKept)
        {
            _packets.RemoveAt(0);
            PacketsGivenUp++;
        }

        _packets.Add(read.AsSpan(start + offset, length - offset).ToArray());
    }

    /// <summary>
    /// Keeps the lengths a group's first frame lists, for the frame that follows. A list
    /// that makes no sense is said and forgotten, and the group it came for goes with it.
    /// </summary>
    private SdioStatus TakeList(byte[] frame, int length)
    {
        // The list follows the two headers, whatever the frame says of where its content
        // starts. A new list is a new group: what the one before failed is forgotten. Until
        // the list checks, its group has no length to be read with.
        int listed = length - HeaderLength;
        _groupLengths = [];
        _groupFailures = 0;
        if (listed == 0 || listed % ListEntry != 0)
        {
            return BadGroup($"list of {listed}");
        }

        int[] lengths = new int[listed / ListEntry];
        for (int i = 0; i < lengths.Length; i++)
        {
            int at = HeaderLength + (i * ListEntry);
            lengths[i] = frame[at] | (frame[at + 1] << 8);

            // Each has room for a frame's headers, and the first for the group's own as well.
            if (lengths[i] < (i == 0 ? 2 * HeaderLength : HeaderLength))
            {
                return BadGroup($"list {i}: {lengths[i]}");
            }
        }

        if (Total(lengths) > LongestGroup)
        {
            return BadGroup($"list adds to {Total(lengths)}");
        }

        _groupLengths = lengths;
        return SdioStatus.Done;
    }

    /// <summary>Counts a list or a group that does not check and keeps what it had wrong.</summary>
    private SdioStatus BadGroup(string fault)
    {
        GroupsBad++;
        GroupFault = fault;
        return SdioStatus.Done;
    }

    /// <summary>
    /// Takes the frames out of a group, each as if it had come alone. Every frame is checked
    /// before any is taken, as the watch's own kernel checks them: a group with one frame
    /// wrong is asked for again whole, a few times, then given up.
    /// </summary>
    /// <param name="length">The group's own length.</param>
    /// <param name="offset">Where its first frame starts.</param>
    /// <param name="lengths">The lengths its list gave, with which it was read.</param>
    private SdioStatus TakeGroup(byte[] frame, int length, int offset, int[] lengths)
    {
        // The group is as long as its list says, to the block: no more is asked of its own
        // length. The last frame's room, the first one's when it is alone, goes to the end
        // of the blocks read.
        int total = Total(lengths);
        int firstRoom = lengths.Length == 1 ? Blocks(total) : lengths[0];
        string? fault = null;
        if (Blocks(length) != Blocks(total))
        {
            fault = $"is {length}, list {total}";
        }
        else if (offset > firstRoom - HeaderLength)
        {
            fault = $"starts {offset} of {firstRoom}";
        }

        int at = 0;
        for (int i = 0; i < lengths.Length && fault is null; i++)
        {
            // The last frame's room goes to the end of the blocks read, as the watch's own kernel gives it.
            int start = i == 0 ? offset : at;
            int room = (i == lengths.Length - 1 ? Blocks(total) : at + lengths[i]) - start;
            int own = frame[start] | (frame[start + 1] << 8);
            int check = frame[start + 2] | (frame[start + 3] << 8);
            int kind = frame[start + KindAt] & KindBits;
            int content = frame[start + OffsetAt];
            if (((own ^ check) & 0xFFFF) != 0xFFFF)
            {
                fault = $"{i}: {own:X} {check:X}";
            }
            else if (own > room || own < HeaderLength)
            {
                fault = $"{i}: {own} in {room}";
            }
            else if (kind != DataKind && kind != EventKind)
            {
                fault = $"{i}: kind {kind}";
            }
            else if (content < HeaderLength || content > own)
            {
                fault = $"{i}: at {content} of {own}";
            }

            at += lengths[i];
        }

        if (fault is not null)
        {
            BadGroup(fault);
            return AskGroupAgain(lengths);
        }

        at = 0;
        for (int i = 0; i < lengths.Length; i++)
        {
            int start = i == 0 ? offset : at;
            Take(frame, start, frame[start] | (frame[start + 1] << 8), frame[start + OffsetAt]);
            at += lengths[i];
        }

        Groups++;
        GroupFrames += lengths.Length;
        LastGroupFrames = lengths.Length;
        LastGroupLength = length;
        return SdioStatus.Done;
    }

    /// <summary>
    /// Asks the firmware for a group again, a few times for one list, then gives the group
    /// up. The list is kept meanwhile: the group comes again without it.
    /// </summary>
    private SdioStatus AskGroupAgain(int[] lengths)
    {
        if (_groupFailures++ < GroupRetries)
        {
            _groupLengths = lengths;
            return Fail(stop: true, again: true);
        }

        return Fail(stop: true, again: false);
    }

    /// <summary>What the lengths of a list add up to.</summary>
    private static int Total(int[] lengths)
    {
        int total = 0;
        for (int i = 0; i < lengths.Length; i++)
        {
            total += lengths[i];
        }

        return total;
    }

    /// <summary>A length filled up to whole blocks of function 2.</summary>
    private static int Blocks(int length)
    {
        return (length + BlockLength - 1) / BlockLength * BlockLength;
    }

    private void Lost(SdioStatus status)
    {
        Bad++;
        LastLoss = status;
    }

    /// <summary>Ends a frame that was not read whole, and asks the firmware for it again when it matters.</summary>
    /// <param name="stop">The command the function is in is stopped first.</param>
    /// <param name="again">The firmware is asked to send the frame again.</param>
    /// <returns>How the chip's own registers answered; the frame itself is given up either way.</returns>
    private SdioStatus Fail(bool stop, bool again)
    {
        if (stop)
        {
            _card.Abort(Bcm4381Loader.FrameFunction);
        }

        SdioStatus status = _card.WriteByte(BcmBackplane.Function, FrameControl, EndRead);
        if (status != SdioStatus.Done)
        {
            return status;
        }

        // Until the chip has let go of what was left of the frame.
        for (int i = 0; i < ReadLeftReads; i++)
        {
            _card.ReadByte(BcmBackplane.Function, ReadLeftHigh, out byte high);
            status = _card.ReadByte(BcmBackplane.Function, ReadLeftLow, out byte low);
            if (status != SdioStatus.Done)
            {
                return status;
            }

            if (high == 0 && low == 0)
            {
                break;
            }
        }

        if (again)
        {
            status = _bus.Write32(_registers + MailboxToChip, SendAgain);
            _awaitingAgain = status == SdioStatus.Done;
        }

        return status;
    }
}
