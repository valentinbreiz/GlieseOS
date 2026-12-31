using System;
using System.Security.Cryptography;
using GlieseOS.Drivers.Bluetooth.Link;
using GlieseOS.Drivers.Crypto;

namespace GlieseOS.Tests;

/// <summary>
/// The phone's half of a pairing, to end one well or to go wrong at a chosen place. It is made
/// of the watch's own arithmetic, so it proves none of it: <c>phone.py</c> does.
/// </summary>
internal sealed class FakePhone(FakeController chip, LinkAddress watch, Action step)
{
    private static readonly LinkAddress s_address = new(true, [0xF0, 0xF1, 0xF2, 0xF3, 0xF4, 0xC5]);

    /// <summary>The key both have, its lowest byte first; empty before a pairing went well.</summary>
    public byte[] Key { get; private set; } = [];

    /// <summary>The bits of the code that were gone through before the watch said no.</summary>
    public int Bits { get; private set; }

    /// <summary>Starts a pairing, up to where the watch shows its code.</summary>
    /// <returns>What <see cref="Finish"/> goes on with.</returns>
    public (byte[] Shared, byte[] OwnX, byte[] WatchX) Start()
    {
        byte[] secret = new byte[P256.Length];
        byte[] x = new byte[P256.Length];
        byte[] y = new byte[P256.Length];
        do
        {
            RandomNumberGenerator.Fill(secret);
        }
        while (!P256.TryMakePoint(secret, x, y));

        Ask([0x01, 0x04, 0x00, 0x0D, 0x10, 0x00, 0x00]);
        byte[] point = Ask([0x0C, .. Turned(x), .. Turned(y)]);
        byte[] shared = new byte[P256.Length];
        byte[] watchX = Turned(point.AsSpan(1, P256.Length));
        P256.TryAgree(secret, watchX, Turned(point.AsSpan(1 + P256.Length, P256.Length)), shared);
        return (shared, x, watchX);
    }

    /// <summary>Goes through the code, then through the proofs.</summary>
    /// <param name="code">What was typed.</param>
    /// <param name="bendsProof">Whether the last proof is not the right one.</param>
    /// <returns>0 when the pairing went well, else why the watch ended it.</returns>
    public byte Finish((byte[] Shared, byte[] OwnX, byte[] WatchX) started, uint code, bool bendsProof = false)
    {
        byte[] own = new byte[PairingMath.NumberLength];
        byte[] theirs = [];
        for (Bits = 0; Bits < 20; Bits++)
        {
            RandomNumberGenerator.Fill(own);
            byte[] promise = new byte[PairingMath.NumberLength];
            PairingMath.Promise(started.OwnX, started.WatchX, own, (byte)(0x80 | ((code >> Bits) & 1)), promise);
            Ask([0x03, .. Turned(promise)]);
            byte[] answer = Ask([0x04, .. Turned(own)]);
            if (answer[0] == 0x05)
            {
                return answer[1];
            }

            theirs = Turned(answer.AsSpan(1));
        }

        byte[] check = new byte[PairingMath.KeyLength];
        byte[] link = new byte[PairingMath.KeyLength];
        PairingMath.Keys(started.Shared, own, theirs, s_address, watch, check, link);
        byte[] typed = new byte[PairingMath.NumberLength];
        typed[13] = (byte)(code >> 16);
        typed[14] = (byte)(code >> 8);
        typed[15] = (byte)code;
        byte[] proof = new byte[PairingMath.NumberLength];
        PairingMath.Proof(check, own, theirs, typed, [0x0D, 0x00, 0x04], s_address, watch, proof);
        proof[0] ^= bendsProof ? (byte)1 : (byte)0;
        byte[] last = Ask([0x0D, .. Turned(proof)]);
        if (last[0] == 0x05)
        {
            return last[1];
        }

        Key = Turned(link);
        return 0;
    }

    /// <summary>Has the link encrypted, as a chip does with a key both sides gave it.</summary>
    /// <param name="number">The number the key is asked for with, 0 for one of the safe pairing.</param>
    /// <returns>Whether the watch gave the phone's own key.</returns>
    public bool Encrypt(byte number = 0)
    {
        int asked = chip.Commands.Count;
        chip.SayEvent(0x3E, 0x05, (byte)FakeController.Handle, 0, number, 0, 0, 0, 0, 0, 0, 0, 0, 0);
        step();
        if (chip.Commands.Count == asked || chip.Commands[^1].Number != 0x201A || !chip.Commands[^1].Parameters.AsSpan(2).SequenceEqual(Key))
        {
            return false;
        }

        chip.SayEvent(0x08, 0x00, (byte)FakeController.Handle, 0, 0x01);
        step();
        return true;
    }

    private byte[] Ask(byte[] message)
    {
        chip.Send(LinkPackets.Pairing, message);
        step();
        return chip.LastOn(LinkPackets.Pairing) ?? [];
    }

    private static byte[] Turned(ReadOnlySpan<byte> bytes)
    {
        byte[] turned = bytes.ToArray();
        Array.Reverse(turned);
        return turned;
    }
}
