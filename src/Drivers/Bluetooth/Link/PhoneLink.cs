using System;
using System.Security.Cryptography;

namespace GlieseOS.Drivers.Bluetooth.Link;

/// <summary>
/// The watch on the air, once its chip runs its firmware: it can be found by its name, takes
/// one phone at a time, has it paired with a code the watch shows (<see cref="PhonePairing"/>),
/// and from then on takes the lines it writes (<see cref="PhoneService"/>). A phone that is not
/// paired reads the watch's name and nothing else, and does not stay.
/// <para>
/// The key of the last phone that was paired is kept in memory: that phone comes back without a
/// code until the watch restarts.
/// </para>
/// <para>
/// One thread calls <see cref="Start"/> then <see cref="Step"/>. The shell reads
/// <see cref="Code"/> and calls <see cref="Decline"/> from another.
/// </para>
/// </summary>
internal sealed class PhoneLink
{
    // The commands of every controller, and those of a low energy one.
    private const ushort Disconnect = 0x0406;
    private const ushort SetEvents = 0x0C01;
    private const ushort SetLowEnergyHost = 0x0C6D;
    private const ushort ReadSharedRoom = 0x1005;
    private const ushort SetLowEnergyEvents = 0x2001;
    private const ushort ReadRoom = 0x2002;
    private const ushort SetAddress = 0x2005;
    private const ushort SetVisibility = 0x2006;
    private const ushort SetWords = 0x2008;
    private const ushort SetMoreWords = 0x2009;
    private const ushort SetVisible = 0x200A;
    private const ushort GiveKey = 0x201A;
    private const ushort HaveNoKey = 0x201B;

    // The events.
    private const byte LinkOver = 0x05;
    private const byte EncryptionChanged = 0x08;
    private const byte ChipBroke = 0x10;
    private const byte PiecesLeft = 0x13;
    private const byte KeyRenewed = 0x30;
    private const byte LowEnergy = 0x3E;

    // The low energy ones, by the first of their parameters.
    private const byte LinkMade = 0x01;
    private const byte KeyAsked = 0x05;

    /// <summary>The events asked for, a bit for each: those above, by their places in the specification's two lists.</summary>
    private const ulong Events = (1UL << 4) | (1UL << 7) | (1UL << 15) | (1UL << 47) | (1UL << 61);
    private const ulong LowEnergyEvents = (1UL << 0) | (1UL << 4);

    /// <summary>Between two calls of the watch on the air: 100 to 150 ms, in steps of 0.625.</summary>
    private const ushort ShortestPause = 160;
    private const ushort LongestPause = 240;

    /// <summary>How long what the watch says of itself can be.</summary>
    private const int WordsLength = 31;

    // What it is made of.
    private const byte AboutFlags = 0x01;
    private const byte AboutServices = 0x07;
    private const byte AboutName = 0x09;

    /// <summary>To be found by any phone, by low energy alone.</summary>
    private const byte Flags = 0x06;

    /// <summary>Why the watch ends a link: who wears it does.</summary>
    private const byte EndedByUser = 0x13;

    private const uint AnswerMicroseconds = 2000000;

    /// <summary>How long a phone that is not paired can stay with no pairing under way.</summary>
    private const ulong StrangerMicroseconds = 30000000;

    /// <summary>The shortest piece a chip of low energy takes.</summary>
    private const int ShortestPiece = 27;

    /// <summary>The most packets one step takes: past it other drivers have their turn.</summary>
    private const int MostPackets = 64;

    private readonly HciPort _port;
    private readonly IDriverLog _log;
    private readonly Func<ulong> _now;
    private readonly byte[] _answer = new byte[LinkPackets.Longest];

    private LinkPackets? _packets;
    private byte[]? _key;
    private byte[]? _newKey;
    private ulong _strangerSince;
    private bool _isEnding;
    private volatile string? _code;
    private volatile bool _declined;

    /// <param name="port">The chip, its firmware running.</param>
    /// <param name="chipAddress">The address the chip gives itself, its lowest byte first.</param>
    /// <param name="name">The name phones see, 29 letters at most.</param>
    /// <param name="random">The kernel's random numbers.</param>
    /// <param name="now">The time, in microseconds since any moment.</param>
    public PhoneLink(HciPort port, ReadOnlySpan<byte> chipAddress, string name, RandomFiller random, IDriverLog log, Func<ulong> now)
    {
        _port = port;
        _log = log;
        _now = now;
        Name = name;

        // The chip's own address belongs to who made it. With its two highest bits set it is one
        // of those a device may take for itself, and it stays the same from one start to the next.
        byte[] own = chipAddress.ToArray();
        own[^1] |= 0xC0;
        Address = new LinkAddress(true, own);
        Random = new ChipRandom(port, random);
        Service = new PhoneService(name);
        Pairing = new PhonePairing(Address, Random, message => _packets?.Send(LinkPackets.Pairing, message));
    }

    /// <summary>The link the kernel runs with, null on a machine without one.</summary>
    public static PhoneLink? Current { get; private set; }

    public string Name { get; }

    public LinkAddress Address { get; }

    public ChipRandom Random { get; }

    public PhoneService Service { get; }

    public PhonePairing Pairing { get; }

    public HciPort Port => _port;

    public LinkPackets? Packets => _packets;

    /// <summary>Whether a phone is connected, and whether what it sends is encrypted with a key made with the watch's code.</summary>
    public bool IsConnected => _packets is { Link: >= 0 };

    public bool IsTrusted { get; private set; }

    /// <summary>Whether the watch has the key of a phone that was paired since it started.</summary>
    public bool HasPhone => _key is not null;

    /// <summary>The code to type on the phone, six digits; null while there is none. Any thread.</summary>
    public string? Code => _code;

    /// <summary>The links made since the start, why the last one ended, and the times a phone asked for a key the watch does not have.</summary>
    public int Links { get; private set; }

    public byte LastEnd { get; private set; }

    public int KeysMissing { get; private set; }

    /// <summary>Why the watch is not on the air any more. Null while it is.</summary>
    public string? Failure { get; private set; }

    /// <summary>Makes a link the kernel's, or takes it away with null.</summary>
    public static void Use(PhoneLink? link)
    {
        Current = link;
    }

    /// <summary>Has the watch say who it is and take a phone.</summary>
    /// <returns>Null once it can be found, else what the chip refused, which <see cref="Failure"/> keeps.</returns>
    public string? Start()
    {
        Failure = StartAll();
        return Failure;
    }

    /// <summary>Who wears the watch does not want the phone the code is for. Any thread.</summary>
    public void Decline()
    {
        _declined = true;
    }

    /// <summary>Has the phone told a line's bytes.</summary>
    /// <returns>False when no paired phone listens.</returns>
    public bool Tell(ReadOnlySpan<byte> text)
    {
        if (!IsTrusted || !Service.IsHeard || _packets is null)
        {
            return false;
        }

        while (!text.IsEmpty)
        {
            int length = Math.Min(text.Length, Service.Server.LongestValue);
            if (!_packets.Send(LinkPackets.Attributes, AttributeServer.Tell(Service.ToPhone, text[..length])))
            {
                return false;
            }

            text = text[length..];
        }

        return true;
    }

    /// <summary>Takes what came from the chip and answers it.</summary>
    /// <returns>Null while the watch is on the air, else why it is not any more: it is then not to be called again.</returns>
    public string? Step()
    {
        if (Failure is null)
        {
            string? failure = StepAll();
            if (failure is not null)
            {
                Stop(failure);
            }

            _code = Pairing.Code;
        }

        return Failure;
    }

    /// <summary>Ends the link for good: the chip is not to be spoken to any more.</summary>
    public void Stop(string why)
    {
        Failure = why;
        IsTrusted = false;
        _packets?.Close();
        Pairing.Begin(null);
        _code = null;
    }

    private string? StartAll()
    {
        _log.Stage("bt: low energy");
        _port.KeepsOthers = true;
        string? failure = Command(SetEvents, BitConverter.GetBytes(Events)) ?? Command(SetLowEnergyEvents, BitConverter.GetBytes(LowEnergyEvents));
        if (failure is not null)
        {
            return failure;
        }

        // A chip that also has the older Bluetooth is told its host knows low energy. One that
        // does not know the command does without.
        failure = Command(SetLowEnergyHost, [1, 0]);
        if (failure is not null)
        {
            if (!_port.WasAnswered)
            {
                return failure;
            }

            _log.Stage($"bt: {failure}, left out");
        }

        failure = ReadRoomOfChip(out int length, out int count);
        if (failure is not null)
        {
            return failure;
        }

        if (length < ShortestPiece || count == 0)
        {
            return $"room for {count} pieces of {length}";
        }

        _log.Stage($"bt: room for {count} pieces of {length}");
        _packets = new LinkPackets(_port, length, count);
        failure = Command(SetAddress, Address.Bytes) ?? SayWhoItIs() ?? BeVisible();
        if (failure is null)
        {
            _log.Stage($"bt: visible, \"{Name}\"");
        }

        return failure;
    }

    /// <summary>Asks the chip how many pieces of a packet it can hold, and how long they can be.</summary>
    private string? ReadRoomOfChip(out int length, out int count)
    {
        length = 0;
        count = 0;
        string? failure = Command(ReadRoom, []);
        ReadOnlySpan<byte> room = _port.Answer;
        if (failure is not null || room.Length < 3)
        {
            return failure;
        }

        length = room[0] | (room[1] << 8);
        count = room[2];
        if (length != 0 && count != 0)
        {
            return null;
        }

        // It has none apart for low energy: the one of the older Bluetooth is for both.
        failure = Command(ReadSharedRoom, []);
        room = _port.Answer;
        if (failure is null && room.Length >= 5)
        {
            length = room[0] | (room[1] << 8);
            count = room[3] | (room[4] << 8);
        }

        return failure;
    }

    /// <summary>What a phone that looks around reads: the line's service, then the name in the answer it asks for.</summary>
    private string? SayWhoItIs()
    {
        // Ones a phone can connect to, from the address the watch took, on the three channels, to anybody.
        byte[] visibility =
        [
            (byte)ShortestPause, (byte)(ShortestPause >> 8), (byte)LongestPause, (byte)(LongestPause >> 8),
            0, 1, 0, 0, 0, 0, 0, 0, 0, 7, 0,
        ];
        byte[] service = PhoneService.LineService;
        byte[] name = System.Text.Encoding.ASCII.GetBytes(Name);
        return Command(SetVisibility, visibility)
            ?? Command(SetWords, Words([2, AboutFlags, Flags, (byte)(1 + service.Length), AboutServices, .. service]))
            ?? Command(SetMoreWords, Words([(byte)(1 + name.Length), AboutName, .. name]));
    }

    private string? BeVisible()
    {
        return Command(SetVisible, [1]);
    }

    /// <summary>Words of the watch as the chip takes them: their length, then room for the longest.</summary>
    private static byte[] Words(byte[] words)
    {
        byte[] all = new byte[1 + WordsLength];
        all[0] = (byte)words.Length;
        words.CopyTo(all, 1);
        return all;
    }

    private string? Command(ushort number, ReadOnlySpan<byte> parameters)
    {
        return _port.Command(number, parameters, AnswerMicroseconds);
    }

    /// <summary>A command the phone can have made pointless meanwhile, by leaving: only a chip that does not answer is a failure.</summary>
    private string? Try(ushort number, ReadOnlySpan<byte> parameters)
    {
        string? failure = Command(number, parameters);
        return _port.WasAnswered ? null : failure;
    }

    private string? StepAll()
    {
        if (_packets is not LinkPackets packets)
        {
            return "not started";
        }

        ulong now = _now();
        string? failure = null;
        for (int i = 0; i < MostPackets && failure is null && _port.TryTake(i != 0, out byte[] packet); i++)
        {
            failure = packet[0] == HciPort.EventPacket
                ? OnEvent(packets, packet[1], packet.AsSpan(HciPort.EventStart), now)
                : OnData(packets, packet, now);

            // The answers go before what came next is looked at: the phone waits for them.
            if (failure is null && !packets.Pump())
            {
                failure = $"data not sent, {_port.Commands} commands before";
            }
        }

        if (failure is not null || packets.Link < 0)
        {
            _declined = false;
            return failure;
        }

        if (_declined)
        {
            _declined = false;
            Pairing.Decline(now);
        }

        // A phone that let its pairing drop, or that never started one, makes room for another.
        bool expired = Pairing.Expire(now);
        if (IsTrusted || Pairing.IsUnderWay)
        {
            _strangerSince = now;
        }

        if ((expired || now - _strangerSince >= StrangerMicroseconds) && !_isEnding)
        {
            _isEnding = true;
            failure = Try(Disconnect, [(byte)packets.Link, (byte)(packets.Link >> 8), EndedByUser]);
        }

        return failure ?? (packets.Pump() ? null : "data not sent");
    }

    private string? OnEvent(LinkPackets packets, byte number, ReadOnlySpan<byte> said, ulong now)
    {
        switch (number)
        {
            case LinkOver when said.Length >= 4 && said[0] == 0 && LinkOf(said, 1) == packets.Link:
                LastEnd = said[3];
                CloseLink(packets);
                return Try(SetVisible, [1]);
            case EncryptionChanged when said.Length >= 4 && LinkOf(said, 1) == packets.Link:
                OnEncryption(said[0] == 0 && said[3] != 0);
                return null;
            case KeyRenewed when said.Length >= 3 && LinkOf(said, 1) == packets.Link:
                OnEncryption(said[0] == 0);
                return null;
            case PiecesLeft when said.Length >= 1 && said.Length >= 1 + (4 * said[0]):
                for (int i = 0; i < said[0]; i++)
                {
                    if (LinkOf(said, 1 + (4 * i)) == packets.Link)
                    {
                        packets.Left(said[3 + (4 * i)] | (said[4 + (4 * i)] << 8));
                    }
                }

                return null;
            case ChipBroke:
                return $"the chip broke ({(said.IsEmpty ? 0 : said[0]):X2})";
            case LowEnergy when said.Length >= 19 && said[0] == LinkMade:
                return OnLink(packets, said, now);
            case LowEnergy when said.Length >= 13 && said[0] == KeyAsked:
                return OnKeyAsked(said);
            default:
                return null;
        }
    }

    private string? OnLink(LinkPackets packets, ReadOnlySpan<byte> said, ulong now)
    {
        if (said[1] != 0)
        {
            // Nobody came after all, and the watch stopped calling.
            return Try(SetVisible, [1]);
        }

        CloseLink(packets);
        packets.Open(LinkOf(said, 2));
        Links++;
        _strangerSince = now;

        // The lowest bit of an address's kind says whether it was drawn.
        Pairing.Begin(new LinkAddress((said[5] & 1) != 0, said.Slice(6, LinkAddress.Length).ToArray()));
        return null;
    }

    /// <summary>The phone turns the encryption on: the chip asks for the key they share.</summary>
    private string? OnKeyAsked(ReadOnlySpan<byte> said)
    {
        // A key made with the safe pairing is asked for with no number. Any other is not the watch's.
        byte[]? key = said.Slice(3, 10).ContainsAnyExcept((byte)0) ? null : _newKey ?? _key;
        if (key is null)
        {
            KeysMissing++;
            return Try(HaveNoKey, said.Slice(1, 2));
        }

        Span<byte> answer = stackalloc byte[2 + PairingMath.KeyLength];
        said.Slice(1, 2).CopyTo(answer);
        key.CopyTo(answer[2..]);
        return Try(GiveKey, answer);
    }

    private void OnEncryption(bool isOn)
    {
        // Only keys made with the code are ever given to the chip.
        IsTrusted = isOn;
        if (isOn && _newKey is not null)
        {
            // The phone that was paired before is not known any more.
            Erase(ref _key);
            _key = _newKey;
            _newKey = null;
        }
    }

    private string? OnData(LinkPackets packets, byte[] packet, ulong now)
    {
        if (!packets.TryAdd(packet, out ushort channel, out ReadOnlySpan<byte> payload))
        {
            return null;
        }

        switch (channel)
        {
            case LinkPackets.Attributes:
                int length = Service.Server.Answer(payload, IsTrusted, _answer);
                if (length != 0)
                {
                    packets.Send(LinkPackets.Attributes, _answer.AsSpan(0, length));
                }

                return null;
            case LinkPackets.Pairing:
                if (Pairing.Take(payload, now) is byte[] key)
                {
                    Erase(ref _newKey);
                    _newKey = key;
                }

                return null;
            case LinkPackets.Signals:
                RejectSignal(packets, payload);
                return null;
            default:
                return null;
        }
    }

    /// <summary>The watch asks nothing of the link and takes no request about it. A request is told so; an answer (an odd number) is not.</summary>
    private static void RejectSignal(LinkPackets packets, ReadOnlySpan<byte> signal)
    {
        const byte Reject = 0x01;
        if (signal.Length >= 4 && signal[0] != Reject && (signal[0] & 1) == 0)
        {
            packets.Send(LinkPackets.Signals, [Reject, signal[1], 2, 0, 0, 0]);
        }
    }

    private void CloseLink(LinkPackets packets)
    {
        packets.Close();
        IsTrusted = false;
        _isEnding = false;
        Erase(ref _newKey);
        Service.Forget();
        Pairing.Begin(null);
    }

    private static void Erase(ref byte[]? key)
    {
        if (key is not null)
        {
            CryptographicOperations.ZeroMemory(key);
            key = null;
        }
    }

    private static int LinkOf(ReadOnlySpan<byte> said, int at)
    {
        return (said[at] | (said[at + 1] << 8)) & 0x0FFF;
    }
}
