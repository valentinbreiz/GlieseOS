using System;
using GlieseOS.Drivers.Wifi.Wpa;

namespace GlieseOS.Drivers.Wifi;

/// <summary>
/// A network the watch is told to join: its name, and its passphrase or the key that comes of
/// it, as bytes. One with neither is open, and is joined only as such. Nothing writes the
/// passphrase anywhere: not to the log, not to the panel, not to the storage, which keeps the
/// key: it opens that network and says nothing of the words it was made of.
/// </summary>
internal sealed class WifiKnownNetwork
{
    private byte[]? _key;

    /// <param name="passphrase">Its passphrase, empty for an open network.</param>
    public WifiKnownNetwork(byte[] name, byte[] passphrase)
    {
        Name = name;
        Passphrase = passphrase;
    }

    private WifiKnownNetwork(byte[] name, byte[] passphrase, byte[] key) : this(name, passphrase)
    {
        _key = key;
    }

    /// <summary>The network's name, as its beacon has it.</summary>
    public byte[] Name { get; }

    /// <summary>What was typed for it; empty for an open network, and for one known by its key.</summary>
    public byte[] Passphrase { get; }

    /// <summary>Whether it asks for nothing.</summary>
    public bool IsOpen => Passphrase.Length == 0 && _key is null;

    /// <summary>A network known by the key its passphrase gave (<see cref="Key"/>).</summary>
    public static WifiKnownNetwork WithKey(byte[] name, byte[] key)
    {
        return new WifiKnownNetwork(name, [], key);
    }

    /// <summary>The network's key. It is worked out of the passphrase the first time, which takes some eight thousand hashes.</summary>
    /// <exception cref="InvalidOperationException">The network is open: it has none.</exception>
    public byte[] Key()
    {
        if (IsOpen)
        {
            throw new InvalidOperationException("An open network has no key.");
        }

        return _key ??= WpaKeys.Master(Passphrase, Name);
    }
}
