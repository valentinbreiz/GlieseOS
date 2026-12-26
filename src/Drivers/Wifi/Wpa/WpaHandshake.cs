using System;

namespace GlieseOS.Drivers.Wifi.Wpa;

/// <summary>How far the exchange of keys of a join got.</summary>
internal enum WpaStep
{
    /// <summary>Nothing came from the access point yet.</summary>
    Waiting,

    /// <summary>The access point's first message was answered.</summary>
    Answered,

    /// <summary>The access point's keys came and checked, and the last message was written.</summary>
    Done,

    /// <summary>Something the access point sent ends the join.</summary>
    Failed,
}

/// <summary>
/// The station's side of the exchange of keys of a join with a passphrase (the "4-way
/// handshake" of IEEE 802.11). The access point sends a number it drew. The station
/// draws one, works the keys of its stay out, and answers with its number and a check
/// only the passphrase gives. The access point, which now has the same keys, sends the
/// key of what it broadcasts, wrapped and checked. The station answers with a last check.
/// <para>
/// This holds no radio: it is given each message as it came and returns the answer to send.
/// The chip is given the keys by whoever sends that answer.
/// </para>
/// </summary>
internal sealed class WpaHandshake
{
    /// <summary>What a message 2 and a message 4 say they are.</summary>
    private const ushort Second = EapolKey.Sha1AndAes | EapolKey.Pairwise | EapolKey.Checked;
    private const ushort Fourth = Second | EapolKey.Secure;

    /// <summary>A key in what message 3 carries: an element of a vendor's kind, the standard's three bytes, then which key.</summary>
    private const byte KeyElement = 0xDD;
    private const int KeyElementHeader = 6;
    private const byte GroupKeyKind = 1;
    private const int GroupKeyHeader = 2;
    private const byte GroupIndexBits = 0x03;

    /// <summary>How many bytes of an access point's count of what it broadcasts the chip is given.</summary>
    public const int SequenceLength = 6;

    private readonly byte[] _master;
    private readonly byte[] _station;
    private readonly byte[] _accessPoint;
    private readonly byte[] _ours;
    private readonly byte[] _theirs;
    private readonly byte[] _nonce;

    private byte[]? _theirNonce;
    private byte[]? _keys;
    private ulong _replay;
    private bool _replaySeen;

    /// <param name="master">The network's key (<see cref="WpaKeys.Master"/>).</param>
    /// <param name="station">This station's address.</param>
    /// <param name="accessPoint">The access point's address.</param>
    /// <param name="ours">The element this station asked to be associated with, whole.</param>
    /// <param name="theirs">The element the access point's beacon says its security in, whole.</param>
    /// <param name="nonce">This station's number for this join, 32 bytes no other join of it had.</param>
    public WpaHandshake(byte[] master, byte[] station, byte[] accessPoint, byte[] ours, byte[] theirs, byte[] nonce)
    {
        _master = master;
        _station = station;
        _accessPoint = accessPoint;
        _ours = ours;
        _theirs = theirs;
        _nonce = nonce;
    }

    public WpaStep Step { get; private set; }

    /// <summary>What ended the join, when something the access point sent did.</summary>
    public string? Failure { get; private set; }

    /// <summary>The first and third messages taken, and the messages passed over.</summary>
    public int Firsts { get; private set; }

    public int Thirds { get; private set; }

    public int PassedOver { get; private set; }

    /// <summary>Why the last message passed over was; empty when none was.</summary>
    public string LastPassedOver { get; private set; } = string.Empty;

    /// <summary>Whether keys came that the chip was not given yet.</summary>
    public bool HasNewKeys { get; private set; }

    /// <summary>The key of what is sent to this station and by it; empty before the keys came.</summary>
    public byte[] PairwiseKey { get; private set; } = [];

    /// <summary>The key of what the access point broadcasts, which of its keys it is, and where the access point is in its count.</summary>
    public byte[] GroupKey { get; private set; } = [];

    public int GroupIndex { get; private set; }

    public byte[] GroupSequence { get; private set; } = [];

    /// <summary>The chip was given the keys.</summary>
    public void KeysGiven()
    {
        HasNewKeys = false;
    }

    /// <summary>Takes a message from the access point.</summary>
    /// <param name="carried">What the packet carried, from the message's first byte.</param>
    /// <returns>The message to answer with; null when there is none to send.</returns>
    public byte[]? Take(ReadOnlySpan<byte> carried)
    {
        if (Step == WpaStep.Failed)
        {
            return null;
        }

        EapolKey? message = EapolKey.Read(carried, out string why);
        if (message is null)
        {
            return PassOver(why);
        }

        // Only what an access point says to one station, with the arithmetic done here.
        if (message.Version != EapolKey.Sha1AndAes)
        {
            return PassOver($"version {message.Version}");
        }

        if (!message.Has(EapolKey.Pairwise | EapolKey.Acknowledge) || message.Has(EapolKey.Request) || message.Has(EapolKey.Error))
        {
            return PassOver($"information {message.Information:X}");
        }

        // Once a message checked, an older count is a message sent again by someone else.
        if (_replaySeen && message.Replay <= _replay)
        {
            return PassOver("an old count");
        }

        return message.Has(EapolKey.Checked) ? Third(message) : First(message);
    }

    /// <summary>The access point's number: the keys are worked out and the station's number sent back, checked.</summary>
    private byte[]? First(EapolKey message)
    {
        // Once the keys are in, the first message of another exchange is not followed: the chip keeps the keys it has.
        if (Step == WpaStep.Done || message.Has(EapolKey.Install))
        {
            return PassOver(Step == WpaStep.Done ? "a first message after the keys" : $"information {message.Information:X}");
        }

        Firsts++;
        _theirNonce = message.Nonce;
        _keys = WpaKeys.Pairwise(_master, _accessPoint, _station, _theirNonce, _nonce);
        byte[] answer = EapolKey.Write(Second, message.Replay, _nonce, _ours);
        EapolKey.Sign(_keys.AsSpan(0, WpaKeys.CheckKeyLength), answer);
        Step = WpaStep.Answered;
        return answer;
    }

    /// <summary>The access point's keys: checked, unwrapped, and answered with a last check.</summary>
    private byte[]? Third(EapolKey message)
    {
        byte[]? keys = _keys;
        if (keys is null || _theirNonce is null)
        {
            return PassOver("a third message before a first");
        }

        // A check that fails is someone else's message or a spoiled one: the exchange goes on.
        if (!message.IsSignedWith(keys.AsSpan(0, WpaKeys.CheckKeyLength)))
        {
            return PassOver("a check that fails");
        }

        if (!message.Nonce.AsSpan().SequenceEqual(_theirNonce))
        {
            return PassOver("another number than the first message's");
        }

        _replay = message.Replay;
        _replaySeen = true;
        if (message.KeyLength != WpaKeys.TemporalKeyLength)
        {
            return Fail($"a key of {message.KeyLength} bytes for what is sent to one");
        }

        if (!message.Has(EapolKey.Encrypted))
        {
            return Fail("the access point's keys came unwrapped");
        }

        byte[]? carried = AesKeyWrap.Unwrap(keys.AsSpan(WpaKeys.CheckKeyLength, WpaKeys.WrapKeyLength), message.Data);
        if (carried is null)
        {
            return Fail("the access point's keys do not unwrap");
        }

        // What the access point says of its security here must be what its beacon said:
        // one that differs is someone answering in its place with weaker terms.
        ReadOnlySpan<byte> said = RsnElement.In(carried);
        if (!said.SequenceEqual(_theirs))
        {
            // Where the two part, for whoever reads the failure: the lengths, then the first byte that differs.
            int at = 0;
            while (at < said.Length && at < _theirs.Length && said[at] == _theirs[at])
            {
                at++;
            }

            string where = at < said.Length && at < _theirs.Length ? $", {said[at]:X2} for {_theirs[at]:X2} at {at}" : string.Empty;
            return Fail($"the access point's security is not its beacon's ({said.Length} bytes for {_theirs.Length}{where})");
        }

        ReadOnlySpan<byte> group = GroupKeyIn(carried);
        if (group.Length != GroupKeyHeader + WpaKeys.TemporalKeyLength)
        {
            return Fail(group.IsEmpty ? "the access point sent no key for what it broadcasts" : $"a key of {group.Length - GroupKeyHeader} bytes for what it broadcasts");
        }

        Thirds++;
        byte[] answer = EapolKey.Write(Fourth, message.Replay, default, default);
        EapolKey.Sign(keys.AsSpan(0, WpaKeys.CheckKeyLength), answer);

        // The same keys sent again are answered and not given to the chip again: its
        // count of what it sent with them would start over.
        if (Step != WpaStep.Done)
        {
            PairwiseKey = keys.AsSpan(WpaKeys.CheckKeyLength + WpaKeys.WrapKeyLength, WpaKeys.TemporalKeyLength).ToArray();
            GroupKey = group.Slice(GroupKeyHeader).ToArray();
            GroupIndex = group[0] & GroupIndexBits;
            GroupSequence = message.Sequence.AsSpan(0, SequenceLength).ToArray();
            HasNewKeys = true;
            Step = WpaStep.Done;
        }

        return answer;
    }

    /// <summary>The key of what the access point broadcasts among what message 3 carries, its two bytes of flags first; empty when there is none.</summary>
    private static ReadOnlySpan<byte> GroupKeyIn(ReadOnlySpan<byte> carried)
    {
        int at = 0;
        while (at + 2 <= carried.Length)
        {
            // What fills the end up: the kind of a key, then zeros.
            int length = carried[at + 1];
            if (carried[at] == KeyElement && length == 0)
            {
                break;
            }

            if (at + 2 + length > carried.Length)
            {
                break;
            }

            ReadOnlySpan<byte> element = carried.Slice(at, 2 + length);
            if (element[0] == KeyElement && element.Length >= KeyElementHeader && element[2] == 0x00 && element[3] == 0x0F && element[4] == 0xAC && element[5] == GroupKeyKind)
            {
                return element.Slice(KeyElementHeader);
            }

            at += 2 + length;
        }

        return default;
    }

    private byte[]? PassOver(string why)
    {
        PassedOver++;
        LastPassedOver = why;
        return null;
    }

    private byte[]? Fail(string why)
    {
        Failure = why;
        Step = WpaStep.Failed;
        return null;
    }
}
