using System.Collections.Generic;

namespace GlieseOS.Drivers.Bench.Models;

/// <summary>
/// A network the model's radio hears: what one access point's beacon says, as the model of
/// the firmware reports it in a scan (<see cref="WifiFirmwareModel"/>).
/// </summary>
internal sealed class ModelNetwork
{
    /// <summary>The beacon's capability bits: an access point's network, an ad-hoc one, and one that encrypts.</summary>
    public const ushort AccessPoint = 0x0001;
    public const ushort AdHoc = 0x0002;
    public const ushort Private = 0x0010;

    /// <summary>Channel words: 20 MHz on 2.4 GHz, on 5 GHz and on 6 GHz, and 80 MHz on 5 GHz, each to be or-ed with a channel.</summary>
    public const ushort On2 = 0x1000;
    public const ushort On5 = 0xD000;
    public const ushort On6 = 0x5000;
    public const ushort Wide5 = 0xE000;

    /// <summary>The ways of proving who one is, as the last byte of their four in the newer element.</summary>
    public const byte Account = 1;
    public const byte Passphrase = 2;
    public const byte Wpa3 = 8;
    public const byte EncryptedOpen = 18;

    /// <param name="name">The network's name, as bytes.</param>
    /// <param name="lastAddressByte">The last byte of the access point's address; the others are the bench's own, of the addresses no maker is given.</param>
    /// <param name="channelWord">The firmware's word for the channel.</param>
    /// <param name="signal">How strong it is heard, in dBm.</param>
    /// <param name="capability">The beacon's capability bits.</param>
    /// <param name="security">The elements that say how it is secured.</param>
    /// <param name="primaryChannel">The channel the beacon is on, for a wide channel; 0 when the word's own channel is it.</param>
    public ModelNetwork(byte[] name, byte lastAddressByte, ushort channelWord, short signal, ushort capability, byte[] security, byte primaryChannel = 0)
    {
        Name = name;
        Address = [0x02, 0x1A, 0x2B, 0x3C, 0x4D, lastAddressByte];
        ChannelWord = channelWord;
        Signal = signal;
        Capability = capability;
        PrimaryChannel = primaryChannel;
        Security = security;

        // A beacon's elements start with the name and the rates.
        List<byte> elements = [0, (byte)name.Length];
        elements.AddRange(name);
        elements.AddRange(new byte[] { 1, 4, 0x82, 0x84, 0x8B, 0x96 });
        elements.AddRange(security);
        Elements = elements.ToArray();
    }

    public byte[] Name { get; }

    public byte[] Address { get; }

    public ushort ChannelWord { get; }

    public byte PrimaryChannel { get; }

    public short Signal { get; }

    public ushort Capability { get; }

    public byte[] Elements { get; }

    /// <summary>The elements that say how it is secured, as its beacon has them.</summary>
    public byte[] Security { get; }

    /// <summary>The word a join names its channel with: the band, twenty megahertz, the channel its beacon is on.</summary>
    public ushort JoinChannelWord => (ushort)((ChannelWord & 0xC000) | 0x1000 | (PrimaryChannel != 0 ? PrimaryChannel : ChannelWord & 0xFF));

    /// <summary>The networks the model hears when it is told nothing else: one of each kind a driver has to tell apart.</summary>
    public static List<ModelNetwork> Around()
    {
        return
        [
            // The same access point heard twice, the weaker time first, on its two bands.
            new ModelNetwork(Ascii("Bench-Home"), 0x58, On2 | 11, -60, AccessPoint | Private, Newer(Passphrase)),
            new ModelNetwork(Ascii("Open Cafe"), 0x01, On2 | 1, -70, AccessPoint, []),
            new ModelNetwork(Ascii("Bench-Home"), 0x50, Wide5 | 106, -61, AccessPoint | Private, Newer(Passphrase), primaryChannel: 100),
            new ModelNetwork([], 0x02, On2 | 6, -75, AccessPoint | Private, Newer(Passphrase)),
            new ModelNetwork(Ascii("Old-WPA"), 0x03, On2 | 3, -80, AccessPoint | Private, First()),
            new ModelNetwork(Ascii("Bench-Home"), 0x58, On2 | 11, -48, AccessPoint | Private, Newer(Passphrase)),
            new ModelNetwork(Ascii("New-WPA3"), 0x04, On5 | 36, -55, AccessPoint | Private, Newer(Wpa3)),
            new ModelNetwork(Ascii("Both"), 0x05, On2 | 6, -66, AccessPoint | Private, Newer(Passphrase, Wpa3)),
            new ModelNetwork(Ascii("Office"), 0x06, On5 | 44, -77, AccessPoint | Private, Newer(Account)),
            new ModelNetwork([(byte)'C', (byte)'a', (byte)'f', 0xC3, 0xA9, (byte)' ', (byte)'d', (byte)'u'], 0x07, On2 | 13, -82, AccessPoint | Private, []),
            new ModelNetwork(Ascii("Two laptops"), 0x08, On2 | 1, -40, AdHoc, []),
            new ModelNetwork(Ascii("Six"), 0x09, On6 | 5, -68, AccessPoint | Private, Newer(Wpa3)),
            new ModelNetwork(new byte[8], 0x0A, On2 | 9, -85, AccessPoint | Private, Newer(Passphrase)),
            new ModelNetwork(Ascii("Hotel"), 0x0B, On5 | 149, -79, AccessPoint | Private, Newer(EncryptedOpen)),
            new ModelNetwork(Ascii("Short element"), 0x0C, On2 | 2, -84, AccessPoint | Private, [48, 2, 1, 0]),

            // An address that answers on two bands, and one that has two names: each is a network of its own.
            new ModelNetwork(Ascii("Both"), 0x05, On5 | 40, -71, AccessPoint | Private, Newer(Passphrase, Wpa3)),
            new ModelNetwork(Ascii("Office-Guest"), 0x06, On5 | 44, -78, AccessPoint, []),

            // And the first one a third time, weaker than it was heard best.
            new ModelNetwork(Ascii("Bench-Home"), 0x58, On2 | 11, -70, AccessPoint | Private, Newer(Passphrase)),
        ];
    }

    /// <summary>The newer element that says how a network is secured: version 1, AES for all and for one, then the ways of proving who one is.</summary>
    public static byte[] Newer(params byte[] ways)
    {
        List<byte> body = [1, 0, 0x00, 0x0F, 0xAC, 4, 1, 0, 0x00, 0x0F, 0xAC, 4, (byte)ways.Length, 0];
        for (int i = 0; i < ways.Length; i++)
        {
            body.AddRange(new byte[] { 0x00, 0x0F, 0xAC, ways[i] });
        }

        body.AddRange(new byte[] { 0, 0 });
        List<byte> element = [48, (byte)body.Count];
        element.AddRange(body);
        return element.ToArray();
    }

    /// <summary>The element of the first WPA, one of Microsoft's: version 1, TKIP for all and for one, a passphrase.</summary>
    public static byte[] First()
    {
        return [221, 22, 0x00, 0x50, 0xF2, 0x01, 1, 0, 0x00, 0x50, 0xF2, 2, 1, 0, 0x00, 0x50, 0xF2, 2, 1, 0, 0x00, 0x50, 0xF2, 2];
    }

    public static byte[] Ascii(string text)
    {
        byte[] bytes = new byte[text.Length];
        for (int i = 0; i < text.Length; i++)
        {
            bytes[i] = (byte)text[i];
        }

        return bytes;
    }
}
