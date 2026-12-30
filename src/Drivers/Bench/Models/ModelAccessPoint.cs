using System;
using GlieseOS.Drivers.Wifi.Wpa;

namespace GlieseOS.Drivers.Bench.Models;

/// <summary>
/// The access point's side of the exchange of keys of a join with a passphrase, for the
/// model of the firmware (<see cref="WifiFirmwareModel"/>): it sends its number, checks the
/// station's answer with the keys its own passphrase gives, sends the key of what it
/// broadcasts, and waits for the last message. It answers as the standard says an access
/// point does, and can be told to do what a station must not accept.
/// <para>
/// Its messages are written and read here byte by byte, not with the kernel's own code for
/// them. Its arithmetic is the kernel's, since a kernel has no other: that arithmetic is
/// checked by itself, against other programs, in tests/WifiBench.
/// </para>
/// </summary>
internal sealed class ModelAccessPoint
{
    /// <summary>The passphrase of the bench's networks.</summary>
    public const string BenchPassphrase = "a bench passphrase";

    /// <summary>What a message's information word says: the access point's two, and the station's two.</summary>
    private const ushort First = 0x008A;
    private const ushort Third = 0x13CA;
    private const ushort Second = 0x010A;
    private const ushort Fourth = 0x030A;

    /// <summary>The access point's message with a new key for what it broadcasts, and the station's answer.</summary>
    private const ushort Group = 0x1382;
    private const ushort GroupAnswer = 0x0302;

    /// <summary>Where a message's fields are.</summary>
    private const int MessageLength = 99;
    private const int InformationAt = 5;
    private const int KeyLengthAt = 7;
    private const int ReplayAt = 9;
    private const int NonceAt = 17;
    private const int SequenceAt = 65;
    private const int CheckAt = 81;
    private const int DataLengthAt = 97;

    private readonly BenchLedger _ledger;
    private readonly byte[] _nonce = new byte[32];

    private byte[] _address = [];
    private byte[] _station = [];
    private byte[] _asked = [];
    private byte[] _element = [];
    private byte[] _name = [];
    private byte[]? _keys;
    private byte[]? _master;
    private byte[]? _masterPassphrase;
    private byte[]? _masterName;
    private ulong _count;
    private bool _thirdSent;

    public ModelAccessPoint(BenchLedger ledger)
    {
        _ledger = ledger;
        for (int i = 0; i < GroupKey.Length; i++)
        {
            GroupKey[i] = (byte)(0xC0 + (i * 7));
        }
    }

    /// <summary>The passphrase the access point has: a station with another gets no keys from it.</summary>
    public byte[] Passphrase { get; set; } = ModelNetwork.Ascii(BenchPassphrase);

    /// <summary>The key of what it broadcasts, which of its keys it is, and where it is in its count.</summary>
    public byte[] GroupKey { get; } = new byte[16];

    public int GroupIndex { get; set; } = 1;

    public byte[] GroupSequence { get; set; } = [0x21, 0x43, 0x65, 0x87, 0xA9, 0xCB, 0, 0];

    /// <summary>An access point that names the key in its first message, as some do.</summary>
    public bool NamesKey { get; set; }

    /// <summary>What a station must not accept: keys whose check fails, keys with other security than the beacon said, and keys with no key for what is broadcast.</summary>
    public bool SpoilsCheck { get; set; }

    public bool ChangesSecurity { get; set; }

    public bool SendsNoGroupKey { get; set; }

    /// <summary>Whether the station's second message checked, how many did not, and whether its last one came and checked.</summary>
    public bool TookSecond { get; private set; }

    public int SecondsRefused { get; private set; }

    public bool TookFourth { get; private set; }

    /// <summary>How many messages of the station's it took in all, and the first and third messages it sent.</summary>
    public int Taken { get; private set; }

    public int FirstsSent { get; private set; }

    public int ThirdsSent { get; private set; }

    /// <summary>The new broadcast keys it sent, and the answers to them that checked.</summary>
    public int GroupsSent { get; private set; }

    public int GroupAnswers { get; private set; }

    /// <summary>The number the station drew, as its last second message that checked had it; empty before.</summary>
    public byte[] StationNonce { get; private set; } = [];

    /// <summary>The key of what is sent to the station, once its second message checked; empty before.</summary>
    public byte[] TemporalKey => _keys is null ? [] : _keys.AsSpan(32, 16).ToArray();

    /// <summary>A station was associated: the exchange starts over for it.</summary>
    /// <param name="asked">The element the station asked to be associated with.</param>
    public void Associate(ModelNetwork network, byte[] station, byte[] asked)
    {
        _address = network.Address;
        _name = network.Name;
        _element = network.Security;
        _station = station;
        _asked = asked;
        _keys = null;
        _thirdSent = false;
        TookSecond = false;
        TookFourth = false;
        SecondsRefused = 0;
        Taken = 0;
        FirstsSent = 0;
        ThirdsSent = 0;

        // A number no other association had: made of the count, which only goes up.
        _count++;
        for (int i = 0; i < _nonce.Length; i++)
        {
            _nonce[i] = (byte)(0xA0 + (i * 3) + (int)_count);
        }
    }

    /// <summary>The access point's first message, with the next count.</summary>
    public byte[] FirstMessage()
    {
        FirstsSent++;
        byte[] named = NamesKey ? [0xDD, 0x14, 0x00, 0x0F, 0xAC, 0x04, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16] : [];
        return Message(First, ++_count, _nonce, new byte[8], named, null);
    }

    /// <summary>The access point's keys again, with the next count: what it sends when the last message did not come.</summary>
    public byte[]? ThirdAgain()
    {
        return _thirdSent && !TookFourth ? ThirdMessage() : null;
    }

    /// <summary>The station's last message was lost on the way: the access point never had it.</summary>
    public void ForgetFourth()
    {
        TookFourth = false;
    }

    /// <summary>The key of what it broadcasts, wrapped and checked, with the next count: what it sends a station that is on, when that key changes.</summary>
    /// <param name="plain">What the message carries in the place of the key; null for the key.</param>
    /// <param name="information">What the message says it is.</param>
    public byte[] GroupMessage(byte[]? plain = null, ushort information = Group)
    {
        byte[] keys = _keys!;
        byte[] carried = plain ?? [0xDD, (byte)(6 + GroupKey.Length), 0x00, 0x0F, 0xAC, 0x01, (byte)GroupIndex, 0x00, .. GroupKey];
        GroupsSent++;
        byte[] message = Message(information, ++_count, new byte[32], GroupSequence, AesKeyWrap.Wrap(keys.AsSpan(16, 16), carried), keys);
        if (SpoilsCheck)
        {
            message[CheckAt + 3] ^= 0x40;
        }

        return message;
    }

    /// <summary>Takes a message from the station.</summary>
    /// <returns>What the access point answers; null when it answers nothing.</returns>
    public byte[]? Take(ReadOnlySpan<byte> message)
    {
        Taken++;
        if (message.Length < MessageLength || message[1] != 3 || message[4] != 2)
        {
            _ledger.Violation($"wifi access point: {message.Length} bytes that are no message of the exchange of keys");
            return null;
        }

        int length = 4 + ((message[2] << 8) | message[3]);
        int carried = (message[DataLengthAt] << 8) | message[DataLengthAt + 1];
        ushort information = (ushort)((message[InformationAt] << 8) | message[InformationAt + 1]);
        if (length != message.Length || MessageLength + carried != length || (message[KeyLengthAt] | message[KeyLengthAt + 1]) != 0)
        {
            _ledger.Violation($"wifi access point: a message of {message.Length} bytes that says {length}, carries {carried}, for a key of {(message[KeyLengthAt] << 8) | message[KeyLengthAt + 1]}");
            return null;
        }

        ulong count = 0;
        for (int i = 0; i < 8; i++)
        {
            count = (count << 8) | message[ReplayAt + i];
        }

        // A station answers the last message it was sent, with that message's count.
        if (count != _count)
        {
            _ledger.Violation($"wifi access point: an answer to message {count} when {_count} was the last sent");
            return null;
        }

        if (information == Second)
        {
            return TakeSecond(message, carried);
        }

        if (information == Fourth)
        {
            TakeFourth(message, carried);
            return null;
        }

        if (information == GroupAnswer && _keys is not null && TookFourth && carried == 0 && Checks(_keys, message))
        {
            GroupAnswers++;
            return null;
        }

        _ledger.Violation($"wifi access point: a message that says {information:X} of itself");
        return null;
    }

    private byte[]? TakeSecond(ReadOnlySpan<byte> message, int carried)
    {
        // The keys its own passphrase gives with the station's number: a station with another passphrase fails this check, and is not answered.
        // The network's key is worked out once for a passphrase and a name: it is some eight thousand hashes.
        if (_master is null || !ReferenceEquals(_masterPassphrase, Passphrase) || !ReferenceEquals(_masterName, _name))
        {
            _master = WpaKeys.Master(Passphrase, _name);
            _masterPassphrase = Passphrase;
            _masterName = _name;
        }

        byte[] keys = WpaKeys.Pairwise(_master, _address, _station, _nonce, message.Slice(NonceAt, 32));
        if (!Checks(keys, message))
        {
            SecondsRefused++;
            return null;
        }

        // What the station says of its security here is what it asked to be associated with.
        if (!message.Slice(MessageLength, carried).SequenceEqual(_asked))
        {
            _ledger.Violation($"wifi access point: message 2 carries {carried} bytes that are not the element the station asked with ({_asked.Length} bytes)");
            return null;
        }

        _keys = keys;
        TookSecond = true;
        StationNonce = message.Slice(NonceAt, 32).ToArray();
        return ThirdMessage();
    }

    private void TakeFourth(ReadOnlySpan<byte> message, int carried)
    {
        if (_keys is null || !_thirdSent || carried != 0 || !Checks(_keys, message))
        {
            _ledger.Violation("wifi access point: a last message that does not check, or that answers no keys");
            return;
        }

        for (int i = 0; i < 32; i++)
        {
            if (message[NonceAt + i] != 0)
            {
                _ledger.Violation("wifi access point: a last message with a number in it");
                return;
            }
        }

        TookFourth = true;
    }

    /// <summary>The access point's keys: its element, then the key of what it broadcasts, wrapped and checked.</summary>
    private byte[] ThirdMessage()
    {
        byte[] keys = _keys!;
        byte[] element = (byte[])_element.Clone();
        if (ChangesSecurity)
        {
            // The first WPA's cipher in the place of AES for what is sent to one: weaker terms than the beacon's.
            element[13] = 2;
        }

        int keyLength = SendsNoGroupKey ? 0 : 8 + GroupKey.Length;
        int plainLength = element.Length + keyLength;
        byte[] plain = new byte[(plainLength + 7) / 8 * 8];
        element.CopyTo(plain, 0);
        if (!SendsNoGroupKey)
        {
            int at = element.Length;
            plain[at] = 0xDD;
            plain[at + 1] = (byte)(6 + GroupKey.Length);
            plain[at + 3] = 0x0F;
            plain[at + 4] = 0xAC;
            plain[at + 5] = 0x01;
            // The key's number, and the bit that says the access point sends with it, as access points set it.
            plain[at + 6] = (byte)(GroupIndex | 0x04);
            GroupKey.CopyTo(plain, at + 8);
        }

        if (plain.Length != plainLength)
        {
            plain[plainLength] = 0xDD;
        }

        _thirdSent = true;
        ThirdsSent++;
        byte[] message = Message(Third, ++_count, _nonce, GroupSequence, AesKeyWrap.Wrap(keys.AsSpan(16, 16), plain), keys);
        if (SpoilsCheck)
        {
            message[CheckAt + 3] ^= 0x40;
        }

        return message;
    }

    /// <summary>Writes one of the access point's messages, checked when it has the keys to.</summary>
    private static byte[] Message(ushort information, ulong count, byte[] nonce, byte[] sequence, byte[] data, byte[]? keys)
    {
        byte[] message = new byte[MessageLength + data.Length];
        message[0] = 2;
        message[1] = 3;
        message[2] = (byte)((message.Length - 4) >> 8);
        message[3] = (byte)(message.Length - 4);
        message[4] = 2;
        message[InformationAt] = (byte)(information >> 8);
        message[InformationAt + 1] = (byte)information;
        message[KeyLengthAt + 1] = 16;
        for (int i = 0; i < 8; i++)
        {
            message[ReplayAt + i] = (byte)(count >> (8 * (7 - i)));
        }

        nonce.CopyTo(message, NonceAt);
        sequence.CopyTo(message, SequenceAt);
        message[DataLengthAt] = (byte)(data.Length >> 8);
        message[DataLengthAt + 1] = (byte)data.Length;
        data.CopyTo(message, MessageLength);
        if (keys is not null)
        {
            WpaKeys.Check(keys.AsSpan(0, 16), message, message.AsSpan(CheckAt, 16));
        }

        return message;
    }

    /// <summary>Whether a message's check is the one the keys give.</summary>
    private static bool Checks(byte[] keys, ReadOnlySpan<byte> message)
    {
        byte[] zeroed = message.ToArray();
        Array.Clear(zeroed, CheckAt, 16);
        byte[] check = new byte[16];
        WpaKeys.Check(keys.AsSpan(0, 16), zeroed, check);
        return message.Slice(CheckAt, 16).SequenceEqual(check);
    }
}
