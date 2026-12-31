using System;
using System.Collections.Generic;

namespace GlieseOS.Drivers.Bluetooth.Link;

/// <summary>
/// What answers a phone that looks for the services of the watch, reads them and writes to
/// them: the attribute protocol, seen from the side that has the attributes (the Core
/// Specification, volume 3, part F). A request gets one answer, made here with nothing else
/// than the table and whether the link is to be trusted.
/// </summary>
internal sealed class AttributeServer
{
    /// <summary>What starts a service in the table, and what says a characteristic of one.</summary>
    public const ushort ServiceType = 0x2800;
    public const ushort CharacteristicType = 0x2803;

    // Why a request is refused.
    public const byte WrongLength = 0x0D;
    private const byte NoSuchHandle = 0x01;
    private const byte NotReadable = 0x02;
    private const byte NotWritable = 0x03;
    private const byte Malformed = 0x04;
    private const byte NotTrusted = 0x05;
    private const byte NotSupported = 0x06;
    private const byte PastTheEnd = 0x07;
    private const byte NothingFound = 0x0A;
    private const byte NoGroupOfThatType = 0x10;

    // The requests, whose answers are one more.
    private const byte Error = 0x01;
    private const byte ExchangeLength = 0x02;
    private const byte FindInformation = 0x04;
    private const byte FindByValue = 0x06;
    private const byte ReadByType = 0x08;
    private const byte Read = 0x0A;
    private const byte ReadFrom = 0x0C;
    private const byte ReadByGroup = 0x10;
    private const byte Write = 0x12;
    private const byte WriteSilently = 0x52;
    private const byte Notify = 0x1B;
    private const byte Confirmation = 0x1E;

    /// <summary>In a request's number: nothing is to be answered to it, even when it is not known.</summary>
    private const byte IsCommand = 0x40;

    /// <summary>How long a message can be before the phone and the watch agreed on more, which is what every phone can.</summary>
    private const int FirstLength = 23;

    /// <summary>A message that writes, or that tells a value, before that value: its number and the attribute.</summary>
    private const int ValueHeader = 3;

    private readonly List<GattAttribute> _table;
    private readonly AttributeWriter _writer;

    /// <param name="table">The attributes, the first of which is number 1.</param>
    /// <param name="writer">Hears what is written.</param>
    public AttributeServer(List<GattAttribute> table, AttributeWriter writer)
    {
        _table = table;
        _writer = writer;
    }

    /// <summary>The longest message either side may send.</summary>
    public int MessageLength { get; private set; } = FirstLength;

    /// <summary>The longest value a phone can be told at once.</summary>
    public int LongestValue => MessageLength - ValueHeader;

    /// <summary>The requests answered, those refused, and why the last of these was.</summary>
    public int Requests { get; private set; }

    public int Refusals { get; private set; }

    public byte LastRefusal { get; private set; }

    /// <summary>Another phone is there: what was agreed on with the last one does not hold.</summary>
    public void Forget()
    {
        MessageLength = FirstLength;
    }

    /// <summary>Makes the message that tells a phone an attribute's new value.</summary>
    /// <param name="value">No longer than <see cref="LongestValue"/>.</param>
    public static byte[] Tell(ushort handle, ReadOnlySpan<byte> value)
    {
        byte[] message = new byte[ValueHeader + value.Length];
        message[0] = Notify;
        message[1] = (byte)handle;
        message[2] = (byte)(handle >> 8);
        value.CopyTo(message.AsSpan(ValueHeader));
        return message;
    }

    /// <summary>Answers a message of the phone.</summary>
    /// <param name="trusted">Whether the link is encrypted with a key made with the watch's code.</param>
    /// <param name="answer">Room for an answer of <see cref="LinkPackets.Longest"/> bytes.</param>
    /// <returns>The answer's length, 0 when there is none to give.</returns>
    public int Answer(ReadOnlySpan<byte> request, bool trusted, Span<byte> answer)
    {
        if (request.IsEmpty)
        {
            return 0;
        }

        byte number = request[0];
        if (number == WriteSilently)
        {
            if (request.Length >= ValueHeader)
            {
                Take(Word(request, 1), request[ValueHeader..], trusted);
            }

            return 0;
        }

        if ((number & IsCommand) != 0 || number == Confirmation)
        {
            return 0;
        }

        Requests++;
        ushort at = request.Length >= 3 ? Word(request, 1) : (ushort)0;
        Span<byte> room = answer[..MessageLength];
        byte error;
        int length;
        switch (number)
        {
            case ExchangeLength when request.Length == 3:
                // The answer says what the watch can. Both then keep to the shorter.
                answer[0] = ExchangeLength + 1;
                answer[1] = LinkPackets.Longest;
                answer[2] = 0;
                MessageLength = Math.Clamp((int)at, FirstLength, LinkPackets.Longest);
                return 3;
            case FindInformation when request.Length == 5:
                error = OnFindInformation(at, Word(request, 3), room, out length, out at);
                break;
            case FindByValue when request.Length >= 7:
                error = OnFindByValue(at, Word(request, 3), Word(request, 5), request[7..], room, out length, out at);
                break;
            case ReadByType when request.Length is 7 or 21:
                error = OnReadByType(at, Word(request, 3), request[5..], trusted, room, out length, out at);
                break;
            case ReadByGroup when request.Length is 7 or 21:
                error = OnReadByGroup(at, Word(request, 3), request[5..], room, out length, out at);
                break;
            case Read when request.Length == 3:
                error = OnRead(at, 0, trusted, room, out length);
                break;
            case ReadFrom when request.Length == 5:
                error = OnRead(at, Word(request, 3), trusted, room, out length);
                break;
            case Write when request.Length >= ValueHeader:
                error = Take(at, request[ValueHeader..], trusted);
                length = 1;
                break;
            case ExchangeLength or FindInformation or FindByValue or ReadByType or ReadByGroup or Read or ReadFrom or Write:
                error = Malformed;
                length = 0;
                break;
            default:
                error = NotSupported;
                length = 0;
                at = 0;
                break;
        }

        if (error == 0)
        {
            answer[0] = (byte)(number + 1);
            return length;
        }

        Refusals++;
        LastRefusal = error;
        answer[0] = Error;
        answer[1] = number;
        answer[2] = (byte)at;
        answer[3] = (byte)(at >> 8);
        answer[4] = error;
        return 5;
    }

    /// <summary>What each attribute between two is.</summary>
    private byte OnFindInformation(ushort first, ushort last, Span<byte> answer, out int length, out ushort at)
    {
        length = 2;
        at = first;
        if (first == 0 || first > last)
        {
            return NoSuchHandle;
        }

        int typeLength = 0;
        for (int handle = first; handle <= last && handle <= _table.Count; handle++)
        {
            // One answer has types of one length.
            byte[] type = _table[handle - 1].Type;
            if ((typeLength != 0 && type.Length != typeLength) || length + 2 + type.Length > answer.Length)
            {
                break;
            }

            typeLength = type.Length;
            Put(answer, length, (ushort)handle);
            type.CopyTo(answer[(length + 2)..]);
            length += 2 + typeLength;
        }

        answer[1] = typeLength == 2 ? (byte)1 : (byte)2;
        return typeLength == 0 ? NothingFound : (byte)0;
    }

    /// <summary>Where the services of a kind are.</summary>
    private byte OnFindByValue(ushort first, ushort last, ushort type, ReadOnlySpan<byte> value, Span<byte> answer, out int length, out ushort at)
    {
        length = 1;
        at = first;
        if (first == 0 || first > last)
        {
            return NoSuchHandle;
        }

        for (int handle = first; type == ServiceType && handle <= last && handle <= _table.Count && length + 4 <= answer.Length; handle++)
        {
            GattAttribute attribute = _table[handle - 1];
            if (attribute.LastOfService != 0 && value.SequenceEqual(attribute.Value))
            {
                Put(answer, length, (ushort)handle);
                Put(answer, length + 2, attribute.LastOfService);
                length += 4;
            }
        }

        return length == 1 ? NothingFound : (byte)0;
    }

    /// <summary>What the attributes of a kind hold.</summary>
    private byte OnReadByType(ushort first, ushort last, ReadOnlySpan<byte> type, bool trusted, Span<byte> answer, out int length, out ushort at)
    {
        const int Longest = 253;
        length = 2;
        at = first;
        if (first == 0 || first > last)
        {
            return NoSuchHandle;
        }

        int valueLength = -1;
        for (int handle = first; handle <= last && handle <= _table.Count; handle++)
        {
            GattAttribute attribute = _table[handle - 1];
            if (!type.SequenceEqual(attribute.Type))
            {
                continue;
            }

            byte refusal = MayRead(attribute, trusted);
            int each = Math.Min(attribute.Value.Length, Math.Min(answer.Length - 4, Longest));
            if (valueLength < 0 && refusal != 0)
            {
                at = (ushort)handle;
                return refusal;
            }

            // One answer has values of one length.
            if (refusal != 0 || (valueLength >= 0 && each != valueLength) || length + 2 + each > answer.Length)
            {
                break;
            }

            valueLength = each;
            Put(answer, length, (ushort)handle);
            attribute.Value.AsSpan(0, each).CopyTo(answer[(length + 2)..]);
            length += 2 + each;
        }

        answer[1] = (byte)(2 + valueLength);
        return valueLength < 0 ? NothingFound : (byte)0;
    }

    /// <summary>The services, with where each ends.</summary>
    private byte OnReadByGroup(ushort first, ushort last, ReadOnlySpan<byte> type, Span<byte> answer, out int length, out ushort at)
    {
        length = 2;
        at = first;
        if (first == 0 || first > last)
        {
            return NoSuchHandle;
        }

        if (type.Length != 2 || Word(type, 0) != ServiceType)
        {
            return NoGroupOfThatType;
        }

        int valueLength = 0;
        for (int handle = first; handle <= last && handle <= _table.Count; handle++)
        {
            GattAttribute attribute = _table[handle - 1];
            if (attribute.LastOfService == 0)
            {
                continue;
            }

            int each = attribute.Value.Length;
            if ((valueLength != 0 && each != valueLength) || length + 4 + each > answer.Length)
            {
                break;
            }

            valueLength = each;
            Put(answer, length, (ushort)handle);
            Put(answer, length + 2, attribute.LastOfService);
            attribute.Value.CopyTo(answer[(length + 4)..]);
            length += 4 + each;
        }

        answer[1] = (byte)(4 + valueLength);
        return valueLength == 0 ? NothingFound : (byte)0;
    }

    /// <summary>What one attribute holds, from a byte of it on.</summary>
    private byte OnRead(ushort handle, int from, bool trusted, Span<byte> answer, out int length)
    {
        length = 1;
        if (handle == 0 || handle > _table.Count)
        {
            return NoSuchHandle;
        }

        GattAttribute attribute = _table[handle - 1];
        byte refusal = MayRead(attribute, trusted);
        if (refusal != 0)
        {
            return refusal;
        }

        if (from > attribute.Value.Length)
        {
            return PastTheEnd;
        }

        int count = Math.Min(attribute.Value.Length - from, answer.Length - 1);
        attribute.Value.AsSpan(from, count).CopyTo(answer[1..]);
        length += count;
        return 0;
    }

    /// <summary>Gives what a phone wrote to who hears it, when it may write there.</summary>
    private byte Take(ushort handle, ReadOnlySpan<byte> value, bool trusted)
    {
        if (handle == 0 || handle > _table.Count)
        {
            return NoSuchHandle;
        }

        GattAccess access = _table[handle - 1].Access;
        if ((access & GattAccess.Write) == 0)
        {
            return NotWritable;
        }

        return (access & GattAccess.Trusted) != 0 && !trusted ? NotTrusted : _writer(handle, value);
    }

    private static byte MayRead(GattAttribute attribute, bool trusted)
    {
        return (attribute.Access & GattAccess.Read) == 0 ? NotReadable : (attribute.Access & GattAccess.Trusted) != 0 && !trusted ? NotTrusted : (byte)0;
    }

    private static ushort Word(ReadOnlySpan<byte> bytes, int at)
    {
        return (ushort)(bytes[at] | (bytes[at + 1] << 8));
    }

    private static void Put(Span<byte> bytes, int at, ushort value)
    {
        bytes[at] = (byte)value;
        bytes[at + 1] = (byte)(value >> 8);
    }
}
