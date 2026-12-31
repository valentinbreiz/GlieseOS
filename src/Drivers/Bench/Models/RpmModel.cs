using System;
using System.Collections.Generic;
using System.Text;
using GlieseOS.Drivers.Rpm;

namespace GlieseOS.Drivers.Bench.Models;

/// <summary>
/// A model of the SW5100's RPM behind the memory it shares with the processor and its doorbell.
/// It holds a driver to what the RPM would not forgive: the memory takes whole words, in the
/// free part of the queue to the RPM and in the two places that are the processor's; the
/// messages come in order, a version, then a channel, then requests; and a request names a
/// line it was told of, at the voltage it was told. Rung at, it answers after some looks.
/// </summary>
internal sealed class RpmModel : IRegisterProvider
{
    private const uint MemoryBytes = 0x4000;
    private const uint Table = 0x3F00;

    /// <summary>Where the model has its queues. The driver is to read it in the table.</summary>
    private const uint OutPlace = 0x1200;
    private const uint InPlace = 0x2A00;

    private const uint OwnChannel = 7;
    private const uint OtherChannel = 9;

    private readonly BenchLedger _ledger;
    private readonly PowerLinesModel? _lines;
    private readonly uint[] _memory = new uint[MemoryBytes / 4];
    private readonly RpmSupply[] _supplies;
    private readonly HashSet<uint> _asked = [];

    private uint _written;
    private bool _rung;
    private int _looks;
    private bool _versionAgreed;
    private bool _spoke;
    private bool _opened;
    private uint _channel;
    private bool _channelTaken;

    /// <param name="supplies">The only lines a request may name, each at the only voltage it may ask.</param>
    /// <param name="queueBytes">The length of both queues.</param>
    public RpmModel(BenchLedger ledger, PowerLinesModel? lines, RpmSupply[] supplies, uint queueBytes = 0x400)
    {
        _ledger = ledger;
        _lines = lines;
        _supplies = supplies;
        QueueBytes = queueBytes;
        uint[] table = [0x67727430, 3, 0x12345678, 0x0100, 0x40, 0x61703272, OutPlace, queueBytes, 0x72326170, InPlace, queueBytes];
        table.CopyTo(_memory, (int)(Table / 4));
    }

    public uint QueueBytes { get; }

    /// <summary>How many times the queue from the RPM is looked at before it answers.</summary>
    public int LooksBeforeAnswer { get; set; } = 3;

    /// <summary>An RPM that never answers, one that answers no request, and one that stops at the version.</summary>
    public bool Silent { get; set; }
    public bool ForgetsRequests { get; set; }
    public bool ForgetsChannel { get; set; }

    /// <summary>One that opens its channel only once it is asked for it, and one that has others.</summary>
    public bool WaitsToBeAsked { get; set; }
    public bool HasOtherChannels { get; set; } = true;

    /// <summary>What it says to a version: another number, or options the first times.</summary>
    public uint VersionAsked { get; set; } = 1;
    public int TimesWithOptions { get; set; }

    /// <summary>What it says is wrong with a request, null when it does it.</summary>
    public string? Fault { get; set; }

    /// <summary>One that cuts its answers in two, says who else's request it did first, and wants to be rung at.</summary>
    public bool CutsAnswers { get; set; }
    public bool AnswersOthersFirst { get; set; }
    public bool WantsRing { get; set; }

    /// <summary>
    /// One that lets go of every line the processor did not ask for, from the moment the link
    /// to it is opened: what the boot firmware had asked for is then nobody's. Whether the
    /// watch's does so is not known. It is what fits a WiFi chip that was gone on the first two
    /// starts that opened the link.
    /// </summary>
    public bool LetsGoOfLines { get; set; }

    /// <summary>What it did, and how many times it was rung at.</summary>
    public List<string> Requests { get; } = [];
    public int Rings { get; private set; }

    /// <summary>The words of the last request, from its mark on.</summary>
    public uint[] LastRequest { get; private set; } = [];

    /// <summary>A word of the shared memory, for a bench to leave something in it.</summary>
    public uint this[uint offset]
    {
        get => _memory[offset / 4];
        set => _memory[offset / 4] = value;
    }

    public static uint TableOffset => Table;

    public static uint OutOffset => OutPlace;

    public static uint InOffset => InPlace;

    /// <summary>Puts a message in the queue from the RPM, as a bench wants it.</summary>
    public void Say(params uint[] words)
    {
        uint writer = _memory[(InPlace / 4) + 1];
        for (int i = 0; i < words.Length + (words.Length % 2); i++)
        {
            _memory[(InPlace + 8 + writer) / 4] = i < words.Length ? words[i] : 0xAAAAAAAA;
            writer = (writer + 4) % QueueBytes;
        }

        _memory[(InPlace / 4) + 1] = writer;
    }

    /// <inheritdoc/>
    public IRegisters Open(int resourceIndex)
    {
        return new Window(this, resourceIndex == RpmLink.DoorbellResource);
    }

    private uint Read(uint offset)
    {
        if (offset % 4 != 0 || offset >= MemoryBytes)
        {
            _ledger.Violation($"rpm: read of 0x{offset:X}");
            return 0;
        }

        if (offset == InPlace + 4 && _rung && !Silent && ++_looks > LooksBeforeAnswer)
        {
            _rung = false;
            _looks = 0;
            Work();
        }

        return _memory[offset / 4];
    }

    private void Write(uint offset, uint value)
    {
        uint reader = _memory[OutPlace / 4];
        uint writer = _memory[(OutPlace / 4) + 1];
        if (offset == OutPlace + 4)
        {
            uint moved = (value + QueueBytes - writer) % QueueBytes;
            if (value >= QueueBytes || value % 8 != 0 || moved != _written)
            {
                _ledger.Violation($"rpm: its queue filled to 0x{value:X} from 0x{writer:X}, with 0x{_written:X} bytes written");
            }

            _written = 0;
        }
        else if (offset == InPlace)
        {
            uint said = _memory[(InPlace / 4) + 1];
            uint old = _memory[InPlace / 4];
            if (value >= QueueBytes || value % 8 != 0 || (value + QueueBytes - old) % QueueBytes > (said + QueueBytes - old) % QueueBytes)
            {
                _ledger.Violation($"rpm: its messages read to 0x{value:X}, past 0x{said:X}");
            }
        }
        else if (offset >= OutPlace + 8 && offset < OutPlace + 8 + QueueBytes && offset % 4 == 0)
        {
            uint free = QueueBytes - ((writer + QueueBytes - reader) % QueueBytes);
            if ((offset - OutPlace - 8 + QueueBytes - writer) % QueueBytes != _written || _written + 4 >= free)
            {
                _ledger.Violation($"rpm: 0x{offset:X} written out of turn");
            }

            _written += 4;
        }
        else
        {
            _ledger.Violation($"rpm: write of 0x{value:X} to 0x{offset:X}, which is not the processor's");
            return;
        }

        _memory[offset / 4] = value;
    }

    private void Ring(uint offset, uint value)
    {
        if (offset != 0x08 || value != 1)
        {
            _ledger.Violation($"rpm: 0x{value:X} rung at 0x{offset:X}");
            return;
        }

        Rings++;
        _rung = true;
        _looks = 0;
    }

    /// <summary>Takes every message in the queue to the RPM.</summary>
    private void Work()
    {
        while (_memory[OutPlace / 4] != _memory[(OutPlace / 4) + 1])
        {
            uint reader = _memory[OutPlace / 4];
            uint head = Queued(reader);
            uint word = Queued(reader + 4);
            uint channel = head >> 16;
            uint bytes = 8;
            switch (head & 0xFFFF)
            {
                case 0:
                    TakeVersion(channel, word);
                    break;
                case 1:
                    if (!_spoke || channel != 1 || word != 0)
                    {
                        _ledger.Violation($"rpm: version {channel} taken, which was not said");
                    }

                    if (!WaitsToBeAsked)
                    {
                        OpenChannel();
                    }

                    break;
                case 2:
                    bytes += (word + 7) / 8 * 8;
                    TakeChannel(channel, word, reader + 8);
                    break;
                case 4:
                    _channelTaken |= channel == OwnChannel;
                    if (channel is not (OwnChannel or OtherChannel))
                    {
                        _ledger.Violation($"rpm: channel {channel} taken, which was not opened");
                    }

                    break;
                case 9:
                    bytes = (16 + Queued(reader + 8) + 7) / 8 * 8;
                    TakeRequest(channel, reader);
                    break;
                default:
                    _ledger.Violation($"rpm: message 0x{head:X8}");
                    break;
            }

            _memory[OutPlace / 4] = (reader + bytes) % QueueBytes;
        }
    }

    private uint Queued(uint place)
    {
        return _memory[(OutPlace + 8 + (place % QueueBytes)) / 4];
    }

    private void TakeVersion(uint version, uint options)
    {
        if (version != 1 || options != 0)
        {
            _ledger.Violation($"rpm: version {version}, options 0x{options:X}");
        }

        Say(1 | (VersionAsked << 16), TimesWithOptions-- > 0 ? 6u : 0u);
        _versionAgreed = true;
        LetGo();
        if (!_spoke)
        {
            _spoke = true;
            Say(0 | (1u << 16), 6);
        }
    }

    private void OpenChannel()
    {
        if (_opened || ForgetsChannel)
        {
            return;
        }

        _opened = true;
        if (HasOtherChannels)
        {
            SayName(OtherChannel, "glink_ssr");
        }

        SayName(OwnChannel, "rpm_requests");
    }

    private void SayName(uint channel, string name)
    {
        uint[] words = new uint[2 + ((name.Length + 1 + 7) / 8 * 2)];
        words[0] = 2 | (channel << 16);
        words[1] = (uint)name.Length + 1;
        for (int i = 0; i < name.Length; i++)
        {
            words[2 + (i / 4)] |= (uint)name[i] << (8 * (i % 4));
        }

        Say(words);
    }

    private void TakeChannel(uint channel, uint length, uint place)
    {
        StringBuilder name = new();
        for (uint i = 0; i < length; i++)
        {
            name.Append((char)((Queued(place + i - (i % 4)) >> (int)(8 * (i % 4))) & 0xFF));
        }

        if (!_versionAgreed || name.ToString() != "rpm_requests\0" || _channel != 0)
        {
            _ledger.Violation($"rpm: channel {channel} opened as {name}, version agreed {_versionAgreed}");
        }

        if (ForgetsChannel)
        {
            return;
        }

        _channel = channel;
        Say(4 | (channel << 16), 0);
        OpenChannel();
    }

    private void TakeRequest(uint channel, uint place)
    {
        uint length = Queued(place + 8);
        uint[] request = new uint[length / 4];
        for (int i = 0; i < request.Length; i++)
        {
            request[i] = Queued(place + 16 + ((uint)i * 4));
        }

        LastRequest = request;
        uint line = request.Length > 5 ? request[5] : 0;
        uint microvolts = (Array.Find(_supplies, supply => supply.Line == line)?.Millivolts ?? 0) * 1000;
        uint[] expected = [0x00716572, 56, request.Length > 2 ? request[2] : 0, 0, 0x616F646C, line, 36, 0x6E657773, 4, 1, 0x7675, 4, microvolts, 0x646D736C, 4, 7];
        bool right = microvolts != 0 && channel == _channel && _channelTaken && _opened && Queued(place + 4) == 0 && Queued(place + 12) == 0 && request.AsSpan().SequenceEqual(expected);
        if (!right)
        {
            _ledger.Violation($"rpm: a request on channel {channel} the watch's own system does not make");
            return;
        }

        if (ForgetsRequests)
        {
            return;
        }

        uint number = request[2];
        if (WantsRing)
        {
            Say(13, 0);
        }

        if (AnswersOthersFirst)
        {
            Answer(number + 100, null);
        }

        if (Fault is null)
        {
            _asked.Add(line);
            _lines?.Turn(line, microvolts, on: true);
            Requests.Add($"line {line} at {microvolts}");
        }

        Answer(number, Fault);
    }

    private void LetGo()
    {
        for (int i = 0; LetsGoOfLines && i < _supplies.Length; i++)
        {
            if (!_asked.Contains(_supplies[i].Line))
            {
                _lines?.Turn(_supplies[i].Line, 0, on: false);
            }
        }
    }

    private void Answer(uint number, string? fault)
    {
        List<uint> words = [0x00716572, 12, 0x2367736D, 4, number];
        if (fault is not null)
        {
            uint[] text = new uint[(fault.Length + 4) / 4];
            for (int i = 0; i < fault.Length; i++)
            {
                text[i / 4] |= (uint)fault[i] << (8 * (i % 4));
            }

            words.Add(0x00727265);
            words.Add((uint)text.Length * 4);
            words.AddRange(text);
            words[1] = (uint)(words.Count - 2) * 4;
        }

        int first = CutsAnswers ? 2 : words.Count;
        Say([9 | (OwnChannel << 16), 0, (uint)first * 4, (uint)(words.Count - first) * 4, .. words.GetRange(0, first)]);
        if (first < words.Count)
        {
            Say([12 | (OwnChannel << 16), 0, (uint)(words.Count - first) * 4, 0, .. words.GetRange(first, words.Count - first)]);
        }
    }

    /// <summary>The shared memory, or the doorbell.</summary>
    private sealed class Window : IRegisters
    {
        private readonly RpmModel _rpm;
        private readonly bool _isDoorbell;

        public Window(RpmModel rpm, bool isDoorbell)
        {
            _rpm = rpm;
            _isDoorbell = isDoorbell;
        }

        /// <inheritdoc/>
        public uint Read32(uint offset)
        {
            if (!_isDoorbell)
            {
                return _rpm.Read(offset);
            }

            _rpm._ledger.Violation($"rpm: doorbell read at 0x{offset:X}");
            return 0;
        }

        /// <inheritdoc/>
        public void Write32(uint offset, uint value)
        {
            if (_isDoorbell)
            {
                _rpm.Ring(offset, value);
            }
            else
            {
                _rpm.Write(offset, value);
            }
        }
    }
}
