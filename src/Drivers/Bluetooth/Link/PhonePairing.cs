using System;
using System.Security.Cryptography;
using GlieseOS.Drivers.Crypto;

namespace GlieseOS.Drivers.Bluetooth.Link;

/// <summary>
/// The pairing of a phone, seen from the watch (the Core Specification, volume 3, part H). The
/// watch shows a code of six digits, which is typed on the phone. Both then hold a key nobody
/// else has, not even one who heard the whole of it: the only pairing that is taken is the one
/// with "secure connections" and a code. The older one, whose key can be found in a moment by
/// who listened to it, and the one without a code, which anybody near can answer, are refused.
/// <para>
/// The code is gone through a bit at a time, twenty times: each device promises a number, then
/// tells it. One who does not have the code is found out at the first bit it guesses wrong.
/// A code serves once.
/// </para>
/// </summary>
internal sealed class PhonePairing
{
    /// <summary>How long the phone can leave a message unanswered, the time to type the code included.</summary>
    private const ulong LimitMicroseconds = 30000000;

    /// <summary>How many pairings in a row can fail before none is taken for a while.</summary>
    private const int FailuresBeforeRest = 3;
    private const ulong RestMicroseconds = 60000000;

    // The messages.
    private const byte Request = 0x01;
    private const byte Response = 0x02;
    private const byte PromiseMessage = 0x03;
    private const byte NumberMessage = 0x04;
    private const byte Failed = 0x05;
    private const byte PointMessage = 0x0C;
    private const byte ProofMessage = 0x0D;

    // Why one is refused.
    private const byte CodeRefused = 0x01;
    private const byte NoOtherWay = 0x02;
    private const byte NotSafeEnough = 0x03;
    private const byte PromiseBroken = 0x04;
    private const byte KeyTooShort = 0x06;
    private const byte UnknownMessage = 0x07;
    private const byte OutOfTurn = 0x08;
    private const byte TooManyTries = 0x09;
    private const byte Malformed = 0x0A;
    private const byte ProofWrong = 0x0B;

    /// <summary>In what a phone asks for: the safe pairing.</summary>
    private const byte SecureConnections = 0x08;

    /// <summary>What the watch asks for: that one, against who would stand between the two, with a key that is kept.</summary>
    private const byte WatchWishes = SecureConnections | 0x04 | 0x01;

    /// <summary>What the watch can do of a code: show it. A phone must be able to have it typed.</summary>
    private const byte ShowsOnly = 0x00;
    private const byte TypesOnly = 0x02;
    private const byte ShowsAndTypes = 0x04;

    private const int KeyLength = PairingMath.KeyLength;
    private const int NumberLength = PairingMath.NumberLength;
    private const int CodeBits = 20;
    private const uint Codes = 1000000;

    private readonly ChipRandom _random;
    private readonly PairingSender _send;
    private readonly LinkAddress _watch;

    private readonly byte[] _secret = new byte[P256.Length];
    private readonly byte[] _watchX = new byte[P256.Length];
    private readonly byte[] _phoneX = new byte[P256.Length];
    private readonly byte[] _shared = new byte[P256.Length];
    private readonly byte[] _promised = new byte[NumberLength];
    private readonly byte[] _phoneNumber = new byte[NumberLength];
    private readonly byte[] _watchNumber = new byte[NumberLength];
    private readonly byte[] _phoneAbilities = new byte[PairingMath.AbilityLength];

    private LinkAddress? _phone;
    private Awaited _awaited;
    private uint _code;
    private int _bit;
    private ulong _heard;
    private int _failuresInARow;
    private ulong _restUntil;

    /// <param name="watch">The watch's address.</param>
    /// <param name="send">Sends the phone the pairing's messages.</param>
    public PhonePairing(LinkAddress watch, ChipRandom random, PairingSender send)
    {
        _watch = watch;
        _random = random;
        _send = send;
    }

    /// <summary>What the watch waits for from the phone.</summary>
    private enum Awaited
    {
        Request,
        Point,
        Promise,
        Number,
        Proof,
    }

    /// <summary>The code to show, six digits; null while there is none to type.</summary>
    public string? Code { get; private set; }

    public bool IsUnderWay => _awaited != Awaited.Request;

    /// <summary>The pairings that ended well and those that did not, and why the last of these did not, a number of the specification.</summary>
    public int Successes { get; private set; }

    public int Failures { get; private set; }

    public byte LastFailure { get; private set; }

    /// <summary>Another phone is on the link, or none: a pairing that was under way is over.</summary>
    /// <param name="phone">The phone's address on this link.</param>
    public void Begin(LinkAddress? phone)
    {
        if (IsUnderWay)
        {
            Count(OutOfTurn, _heard);
        }

        End();
        _phone = phone;
    }

    /// <summary>Takes a message of the phone.</summary>
    /// <param name="now">The time, in microseconds since any moment.</param>
    /// <returns>The key the link is to be encrypted with, its lowest byte first, once both devices proved they have it; else null.</returns>
    public byte[]? Take(ReadOnlySpan<byte> message, ulong now)
    {
        if (message.IsEmpty || _phone is null)
        {
            return null;
        }

        _heard = now;
        switch (message[0])
        {
            case Request:
                // A phone can start over: what was under way is forgotten.
                End();
                OnRequest(message, now);
                return null;
            case PointMessage when _awaited == Awaited.Point:
                OnPoint(message, now);
                return null;
            case PromiseMessage when _awaited == Awaited.Promise:
                OnPromise(message, now);
                return null;
            case NumberMessage when _awaited == Awaited.Number:
                OnNumber(message, now);
                return null;
            case ProofMessage when _awaited == Awaited.Proof:
                return OnProof(message, _phone, now);
            case Failed:
                if (IsUnderWay)
                {
                    Count(message.Length > 1 ? message[1] : OutOfTurn, now);
                    End();
                }

                return null;
            default:
                Refuse(message[0] is > 0 and <= 0x0E ? OutOfTurn : UnknownMessage, now);
                return null;
        }
    }

    /// <summary>Who wears the watch does not want this phone.</summary>
    public void Decline(ulong now)
    {
        if (IsUnderWay)
        {
            Refuse(CodeRefused, now);
        }
    }

    /// <summary>Ends a pairing the phone left.</summary>
    /// <returns>True when it did: nothing more is taken on that link, which is to be ended.</returns>
    public bool Expire(ulong now)
    {
        if (!IsUnderWay || now - _heard < LimitMicroseconds)
        {
            return false;
        }

        Count(CodeRefused, now);
        End();
        return true;
    }

    private void OnRequest(ReadOnlySpan<byte> message, ulong now)
    {
        if (now < _restUntil)
        {
            Refuse(TooManyTries, now);
            return;
        }

        if (message.Length != 7)
        {
            Refuse(Malformed, now);
            return;
        }

        byte ability = message[1];
        bool hasOther = message[2] != 0;
        byte wishes = message[3];
        if (hasOther)
        {
            Refuse(NoOtherWay, now);
            return;
        }

        if ((wishes & SecureConnections) == 0 || ability is not TypesOnly and not ShowsAndTypes)
        {
            Refuse(NotSafeEnough, now);
            return;
        }

        if (message[4] < KeyLength)
        {
            Refuse(KeyTooShort, now);
            return;
        }

        _phoneAbilities[0] = wishes;
        _phoneAbilities[1] = message[2];
        _phoneAbilities[2] = ability;

        // Neither device needs another key of the other than the one they make.
        _send([Response, ShowsOnly, 0, WatchWishes, KeyLength, 0, 0]);
        _awaited = Awaited.Point;
    }

    private void OnPoint(ReadOnlySpan<byte> message, ulong now)
    {
        Span<byte> y = stackalloc byte[P256.Length];
        if (message.Length != 1 + (2 * P256.Length))
        {
            Refuse(Malformed, now);
            return;
        }

        Reverse(message.Slice(1, P256.Length), _phoneX);
        Reverse(message[(1 + P256.Length)..], y);

        Span<byte> watchY = stackalloc byte[P256.Length];
        do
        {
            _random.Fill(_secret);
        }
        while (!P256.TryMakePoint(_secret, _watchX, watchY));

        // A point that is not of the curve would tell of the number just drawn. The watch's own
        // sent back would have it prove the code to itself.
        if (_phoneX.AsSpan().SequenceEqual(_watchX) || !P256.TryAgree(_secret, _phoneX, y, _shared))
        {
            Refuse(ProofWrong, now);
            return;
        }

        CryptographicOperations.ZeroMemory(_secret);
        Span<byte> answer = stackalloc byte[1 + (2 * P256.Length)];
        answer[0] = PointMessage;
        Reverse(_watchX, answer.Slice(1, P256.Length));
        Reverse(watchY, answer[(1 + P256.Length)..]);
        _send(answer);

        _code = DrawCode();
        _bit = 0;
        _awaited = Awaited.Promise;
        Code = $"{_code:D6}";
    }

    private void OnPromise(ReadOnlySpan<byte> message, ulong now)
    {
        if (message.Length != 1 + NumberLength)
        {
            Refuse(Malformed, now);
            return;
        }

        Reverse(message[1..], _promised);
        _random.Fill(_watchNumber);
        Span<byte> promise = stackalloc byte[NumberLength];
        PairingMath.Promise(_watchX, _phoneX, _watchNumber, BitOfCode(), promise);
        SendNumber(PromiseMessage, promise);
        _awaited = Awaited.Number;
    }

    private void OnNumber(ReadOnlySpan<byte> message, ulong now)
    {
        if (message.Length != 1 + NumberLength)
        {
            Refuse(Malformed, now);
            return;
        }

        Reverse(message[1..], _phoneNumber);
        Span<byte> promise = stackalloc byte[NumberLength];
        PairingMath.Promise(_phoneX, _watchX, _phoneNumber, BitOfCode(), promise);
        if (!CryptographicOperations.FixedTimeEquals(promise, _promised))
        {
            Refuse(PromiseBroken, now);
            return;
        }

        SendNumber(NumberMessage, _watchNumber);
        _bit++;
        _awaited = _bit < CodeBits ? Awaited.Promise : Awaited.Proof;
    }

    private byte[]? OnProof(ReadOnlySpan<byte> message, LinkAddress phone, ulong now)
    {
        if (message.Length != 1 + NumberLength)
        {
            Refuse(Malformed, now);
            return null;
        }

        Span<byte> check = stackalloc byte[KeyLength];
        Span<byte> link = stackalloc byte[KeyLength];
        PairingMath.Keys(_shared, _phoneNumber, _watchNumber, phone, _watch, check, link);

        Span<byte> code = stackalloc byte[NumberLength];
        code.Clear();
        code[^1] = (byte)_code;
        code[^2] = (byte)(_code >> 8);
        code[^3] = (byte)(_code >> 16);

        Span<byte> theirs = stackalloc byte[NumberLength];
        Span<byte> proof = stackalloc byte[NumberLength];
        Reverse(message[1..], theirs);
        PairingMath.Proof(check, _phoneNumber, _watchNumber, code, _phoneAbilities, phone, _watch, proof);
        if (!CryptographicOperations.FixedTimeEquals(proof, theirs))
        {
            Refuse(ProofWrong, now);
            return null;
        }

        PairingMath.Proof(check, _watchNumber, _phoneNumber, code, [WatchWishes, 0, ShowsOnly], _watch, phone, proof);
        SendNumber(ProofMessage, proof);
        Successes++;
        _failuresInARow = 0;
        End();
        byte[] key = new byte[KeyLength];
        Reverse(link, key);
        return key;
    }

    /// <summary>A code, each as likely as another.</summary>
    private uint DrawCode()
    {
        const uint Even = uint.MaxValue / Codes * Codes;
        Span<byte> drawn = stackalloc byte[4];
        uint value;
        do
        {
            _random.Fill(drawn);
            value = BitConverter.ToUInt32(drawn);
        }
        while (value >= Even);

        return value % Codes;
    }

    private byte BitOfCode()
    {
        return (byte)(0x80 | ((_code >> _bit) & 1));
    }

    private void SendNumber(byte kind, ReadOnlySpan<byte> number)
    {
        Span<byte> message = stackalloc byte[1 + NumberLength];
        message[0] = kind;
        Reverse(number, message[1..]);
        _send(message);
    }

    private void Refuse(byte why, ulong now)
    {
        _send([Failed, why]);
        Count(why, now);
        End();
    }

    private void Count(byte why, ulong now)
    {
        Failures++;
        LastFailure = why;

        // A phone told to wait did not try.
        if (why != TooManyTries && ++_failuresInARow >= FailuresBeforeRest)
        {
            _failuresInARow = 0;
            _restUntil = now + RestMicroseconds;
        }
    }

    /// <summary>Forgets everything of the pairing that was under way.</summary>
    private void End()
    {
        _awaited = Awaited.Request;
        Code = null;
        _code = 0;
        CryptographicOperations.ZeroMemory(_secret);
        CryptographicOperations.ZeroMemory(_shared);
    }

    /// <summary>Copies a number with its bytes the other way: the lowest goes first on the air.</summary>
    private static void Reverse(ReadOnlySpan<byte> from, Span<byte> to)
    {
        for (int i = 0; i < from.Length; i++)
        {
            to[from.Length - 1 - i] = from[i];
        }
    }
}
