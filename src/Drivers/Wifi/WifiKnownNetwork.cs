namespace GlieseOS.Drivers.Wifi;

/// <summary>
/// A network the watch is told to join: its name and its passphrase, as bytes. Nothing
/// writes the passphrase anywhere: not to the log, not to the panel.
/// </summary>
internal sealed class WifiKnownNetwork
{
    public WifiKnownNetwork(byte[] name, byte[] passphrase)
    {
        Name = name;
        Passphrase = passphrase;
    }

    /// <summary>The network's name, as its beacon has it.</summary>
    public byte[] Name { get; }

    public byte[] Passphrase { get; }
}
