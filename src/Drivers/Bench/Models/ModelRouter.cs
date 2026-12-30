using System;
using System.Collections.Generic;

namespace GlieseOS.Drivers.Bench.Models;

/// <summary>
/// What is behind the bench's access points: a router that gives a station an address
/// (DHCP), says its own when asked for it (ARP) and answers an echo (ICMP). Told to, it then
/// reads what the station says on a port (TCP, <see cref="ModelReader"/>). It gives an
/// address as RFC 2131 says and dnsmasq does: to everyone when the station asks for that,
/// else to the address it offers, which a station may not take yet; and it says nothing to
/// a request that names no server. It reads what a
/// station sends byte by byte, checksums too, and what is not as the standards say goes to
/// the ledger. Of what it has no answer for, it keeps a count.
/// </summary>
internal sealed class ModelRouter
{
    public const ushort Internet = 0x0800;
    public const ushort AddressQuestion = 0x0806;

    private const int HeaderLength = 14;
    private const int InternetLength = 20;
    private const int DatagramLength = 8;
    private const int LeaseLength = 240;
    private const byte Datagrams = 17;
    private const byte Echoes = 1;
    private const byte Segments = 6;
    private const int SegmentSumAt = 16;
    private const int ServerPort = 67;
    private const int ClientPort = 68;
    private const byte Discover = 1;
    private const byte Offer = 2;
    private const byte Request = 3;
    private const byte Given = 5;
    private const byte Declined = 6;

    private readonly BenchLedger _ledger;
    private byte[]? _next;

    public ModelRouter(BenchLedger ledger)
    {
        _ledger = ledger;
    }

    /// <summary>The router's own address on the wire and on the network, and the one it gives.</summary>
    public byte[] HardwareAddress { get; } = [0x02, 0x1A, 0x2B, 0x3C, 0x4D, 0x01];

    public byte[] OwnAddress { get; } = [192, 168, 77, 1];

    public byte[] GivenAddress { get; } = [192, 168, 77, 20];

    /// <summary>
    /// Another address of its network a station may have, set by hand and not given: null for
    /// none. The router has no say in it, and answers what comes from it all the same.
    /// </summary>
    public byte[]? AddressByHand { get; set; }

    /// <summary>How many times it says nothing when asked for an address, and whether it declines the address it offered.</summary>
    public int UnansweredDiscovers { get; set; }

    public bool Declines { get; set; }

    /// <summary>Who reads what a station says on a port, once the station has asked for an echo; null for nobody.</summary>
    public ModelReader? Reader { get; set; }

    /// <summary>What it was asked and answered, and what it had no answer for.</summary>
    public int Discovers { get; private set; }

    public int Requests { get; private set; }

    /// <summary>The requests that named no server, or another, and got no answer.</summary>
    public int RequestsUnnamed { get; private set; }

    public int AddressQuestions { get; private set; }

    public int EchoesAnswered { get; private set; }

    /// <summary>Those of them asked for from the address set by hand.</summary>
    public int EchoesByHand { get; private set; }

    public int Unanswered { get; private set; }

    /// <summary>The first bytes of what it had no answer for, for a check to read.</summary>
    public List<byte[]> Others { get; } = [];

    /// <summary>Takes a packet from the station.</summary>
    /// <param name="packet">The packet, from the address it goes to.</param>
    /// <returns>The packet it answers with; null when it answers nothing.</returns>
    public byte[]? Take(ReadOnlySpan<byte> packet)
    {
        int type = (packet[12] << 8) | packet[13];
        byte[]? answer = type switch
        {
            AddressQuestion => TakeQuestion(packet),
            Internet => TakeInternet(packet),
            _ => null,
        };
        if (answer is null)
        {
            Unanswered++;
            Others.Add(packet.ToArray());
        }

        return answer;
    }

    /// <summary>What the router sends of itself, after its answer to what it last took; null for nothing.</summary>
    public byte[]? Next()
    {
        byte[]? next = _next;
        _next = null;
        return next;
    }

    private byte[]? TakeQuestion(ReadOnlySpan<byte> packet)
    {
        ReadOnlySpan<byte> question = packet.Slice(HeaderLength);
        if (question.Length < 28 || Read(question, 0) != 1 || Read(question, 2) != Internet || question[4] != 6 || question[5] != 4)
        {
            _ledger.Violation($"wifi router: a question about an address of {question.Length} bytes that is not one");
            return null;
        }

        if (Read(question, 6) != 1 || !question.Slice(24, 4).SequenceEqual(OwnAddress))
        {
            return null;
        }

        if (!question.Slice(8, 6).SequenceEqual(packet.Slice(6, 6)))
        {
            _ledger.Violation("wifi router: a question about an address from another station than says it");
            return null;
        }

        AddressQuestions++;
        byte[] answer = new byte[HeaderLength + 28];
        Address(answer, packet.Slice(6, 6), AddressQuestion);
        question.Slice(0, 6).CopyTo(answer.AsSpan(HeaderLength));
        answer[HeaderLength + 7] = 2;
        HardwareAddress.CopyTo(answer, HeaderLength + 8);
        OwnAddress.CopyTo(answer, HeaderLength + 14);
        question.Slice(8, 10).CopyTo(answer.AsSpan(HeaderLength + 18));
        return answer;
    }

    private byte[]? TakeInternet(ReadOnlySpan<byte> packet)
    {
        ReadOnlySpan<byte> carried = packet.Slice(HeaderLength);
        int length = carried.Length < InternetLength ? 0 : Read(carried, 2);
        if (carried.Length < InternetLength || carried[0] != 0x45 || length < InternetLength || length > carried.Length || Sum(carried.Slice(0, InternetLength), 0) != 0xFFFF)
        {
            _ledger.Violation($"wifi router: a packet of the internet's of {carried.Length} bytes that says {length}, or whose header does not check");
            return null;
        }

        carried = carried.Slice(0, length);
        ReadOnlySpan<byte> body = carried.Slice(InternetLength);
        if (carried[9] == Echoes && carried.Slice(16, 4).SequenceEqual(OwnAddress))
        {
            return TakeEcho(packet, carried, body);
        }

        if (carried[9] == Segments && Reader is not null && carried.Slice(16, 4).SequenceEqual(OwnAddress) && Reader.IsFor(body))
        {
            if (Sum(body, Sum(carried.Slice(12, 8), Segments + body.Length)) != 0xFFFF)
            {
                _ledger.Violation($"wifi router: a segment of {body.Length} bytes that does not check");
                return null;
            }

            byte[]? segment = Reader.Take(body);
            return segment is null ? null : CarrySegment(packet.Slice(6, 6), carried.Slice(12, 4), segment);
        }

        if (carried[9] == Datagrams && body.Length >= DatagramLength && Read(body, 2) == ServerPort)
        {
            return TakeLease(packet, carried, body);
        }

        return null;
    }

    private byte[]? TakeEcho(ReadOnlySpan<byte> packet, ReadOnlySpan<byte> carried, ReadOnlySpan<byte> body)
    {
        if (body.Length < 8 || body[0] != 8 || Sum(body, 0) != 0xFFFF)
        {
            _ledger.Violation($"wifi router: {body.Length} bytes that are no question for an echo, or do not check");
            return null;
        }

        // Only the router's own address on the wire leads to it, and only the address it gave
        // is a station's, or the one set by hand where there is one.
        ReadOnlySpan<byte> from = carried.Slice(12, 4);
        bool byHand = AddressByHand is not null && from.SequenceEqual(AddressByHand);
        if (!packet.Slice(0, 6).SequenceEqual(HardwareAddress) || (!byHand && !from.SequenceEqual(GivenAddress)))
        {
            _ledger.Violation("wifi router: an echo asked for from another address than the one given, or sent to another station");
            return null;
        }

        EchoesAnswered++;
        if (EchoesAnswered == 1 && Reader is not null)
        {
            _next = CarrySegment(packet.Slice(6, 6), from, Reader.Open());
        }

        if (byHand)
        {
            EchoesByHand++;
        }

        byte[] echo = body.ToArray();
        echo[0] = 0;
        Write(echo, 2, 0);
        Write(echo, 2, (ushort)~Sum(echo, 0));
        return Carry(packet.Slice(6, 6), Echoes, carried.Slice(12, 4), echo);
    }

    private byte[]? TakeLease(ReadOnlySpan<byte> packet, ReadOnlySpan<byte> carried, ReadOnlySpan<byte> body)
    {
        ReadOnlySpan<byte> asked = body.Slice(DatagramLength);
        if (Read(body, 0) != ClientPort || Read(body, 4) != body.Length || (Read(body, 6) != 0 && SumOfDatagram(carried, body) != 0xFFFF))
        {
            _ledger.Violation($"wifi router: a datagram of {body.Length} bytes that says {Read(body, 4)}, or does not check");
            return null;
        }

        bool whole = asked.Length > LeaseLength && asked[0] == 1 && asked[1] == 1 && asked[2] == 6
            && asked[236] == 0x63 && asked[237] == 0x82 && asked[238] == 0x53 && asked[239] == 0x63
            && asked.Slice(28, 6).SequenceEqual(packet.Slice(6, 6));
        byte kind = 0;
        bool wantsGiven = false;
        bool namesServer = false;
        int at = LeaseLength;
        while (whole && at < asked.Length && asked[at] != 0xFF)
        {
            if (asked[at] == 0)
            {
                at++;
                continue;
            }

            int end = at + 1 < asked.Length ? at + 2 + asked[at + 1] : int.MaxValue;
            if (end > asked.Length)
            {
                whole = false;
                break;
            }

            if (asked[at] == 53)
            {
                kind = asked[at + 2];
            }
            else if (asked[at] == 50)
            {
                wantsGiven = asked.Slice(at + 2, asked[at + 1]).SequenceEqual(GivenAddress);
            }
            else if (asked[at] == 54)
            {
                namesServer = asked.Slice(at + 2, asked[at + 1]).SequenceEqual(OwnAddress);
            }

            at = end;
        }

        if (!whole || at >= asked.Length)
        {
            _ledger.Violation($"wifi router: {asked.Length} bytes that ask for no address as a station does");
            return null;
        }

        if (kind == Discover)
        {
            Discovers++;
            if (UnansweredDiscovers > 0)
            {
                UnansweredDiscovers--;
                return null;
            }

            return Lease(packet, asked, Offer);
        }

        if (kind == Request)
        {
            Requests++;
            if (!namesServer)
            {
                RequestsUnnamed++;
                return null;
            }

            if (!wantsGiven)
            {
                _ledger.Violation("wifi router: another address asked for than the one offered");
            }

            return Lease(packet, asked, wantsGiven && !Declines ? Given : Declined);
        }

        return null;
    }

    /// <summary>What a router says about an address: the request's own number and station back, the address, then how to use it.</summary>
    private byte[] Lease(ReadOnlySpan<byte> packet, ReadOnlySpan<byte> asked, byte kind)
    {
        byte[] options =
        [
            53, 1, kind,
            54, 4, .. OwnAddress,
            51, 4, 0, 1, 0x51, 0x80,
            1, 4, 255, 255, 255, 0,
            3, 4, .. OwnAddress,
            6, 4, .. OwnAddress,
            255,
        ];
        byte[] body = new byte[DatagramLength + LeaseLength + options.Length];
        Write(body, 0, ServerPort);
        Write(body, 2, ClientPort);
        Write(body, 4, (ushort)body.Length);
        Span<byte> said = body.AsSpan(DatagramLength);
        said[0] = 2;
        said[1] = 1;
        said[2] = 6;
        asked.Slice(4, 4).CopyTo(said.Slice(4));
        asked.Slice(10, 2).CopyTo(said.Slice(10));
        if (kind != Declined)
        {
            GivenAddress.CopyTo(said.Slice(16));
        }

        OwnAddress.CopyTo(said.Slice(20));
        asked.Slice(28, 16).CopyTo(said.Slice(28));
        asked.Slice(236, 4).CopyTo(said.Slice(236));
        options.CopyTo(said.Slice(LeaseLength));
        bool toAll = (asked[10] & 0x80) != 0 || kind == Declined;
        byte[] everyone = [0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF];
        return Carry(toAll ? everyone : packet.Slice(6, 6), Datagrams, toAll ? everyone.AsSpan(0, 4) : GivenAddress, body);
    }

    private byte[] CarrySegment(ReadOnlySpan<byte> to, ReadOnlySpan<byte> toAddress, byte[] segment)
    {
        int addresses = Sum(OwnAddress, Sum(toAddress, Segments + segment.Length));
        Write(segment, SegmentSumAt, (ushort)~Sum(segment, addresses));
        return Carry(to, Segments, toAddress, segment);
    }

    private byte[] Carry(ReadOnlySpan<byte> to, byte kind, ReadOnlySpan<byte> toAddress, byte[] body)
    {
        byte[] answer = new byte[HeaderLength + InternetLength + body.Length];
        Address(answer, to, Internet);
        Span<byte> header = answer.AsSpan(HeaderLength, InternetLength);
        header[0] = 0x45;
        Write(answer, HeaderLength + 2, (ushort)(InternetLength + body.Length));
        header[8] = 64;
        header[9] = kind;
        OwnAddress.CopyTo(header.Slice(12));
        toAddress.CopyTo(header.Slice(16));
        Write(answer, HeaderLength + 10, (ushort)~Sum(header, 0));
        body.CopyTo(answer, HeaderLength + InternetLength);
        return answer;
    }

    private void Address(byte[] packet, ReadOnlySpan<byte> to, ushort type)
    {
        to.CopyTo(packet);
        HardwareAddress.CopyTo(packet, 6);
        Write(packet, 12, type);
    }

    /// <summary>The sum a datagram's check is made of: its own bytes, and who sends it to whom.</summary>
    private static int SumOfDatagram(ReadOnlySpan<byte> carried, ReadOnlySpan<byte> body)
    {
        return Sum(body, Sum(carried.Slice(12, 8), Datagrams + body.Length));
    }

    private static int Sum(ReadOnlySpan<byte> bytes, int from)
    {
        int sum = from;
        for (int i = 0; i < bytes.Length; i++)
        {
            sum += (i & 1) == 0 ? bytes[i] << 8 : bytes[i];
        }

        while (sum > 0xFFFF)
        {
            sum = (sum & 0xFFFF) + (sum >> 16);
        }

        return sum;
    }

    private static int Read(ReadOnlySpan<byte> bytes, int at)
    {
        return (bytes[at] << 8) | bytes[at + 1];
    }

    private static void Write(byte[] bytes, int at, ushort value)
    {
        bytes[at] = (byte)(value >> 8);
        bytes[at + 1] = (byte)value;
    }
}
