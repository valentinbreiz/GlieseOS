using System;
using System.IO;
using GlieseOS.Drivers.Wifi.Wpa;

namespace GlieseOS.Drivers.Wifi;

/// <summary>
/// The network a build joins, when it was told one: a text file embedded in the kernel
/// (<c>-p:WifiNetwork=&lt;file&gt;</c>, GlieseOS.csproj) with a line <c>ssid=</c> and a line
/// <c>passphrase=</c>, each up to the line's end. The watch has nowhere to keep a
/// passphrase and no keyboard to type one, so the build carries it, in clear: such a kernel
/// is for the watch of whoever owns the network, and the file stays out of the repository.
/// A build that was not told joins nothing.
/// </summary>
internal static class WifiNetworkFile
{
    /// <summary>The name the file is embedded under (GlieseOS.csproj).</summary>
    private const string ResourceName = "GlieseOS/Wifi/network.txt";

    private const string NameKey = "ssid=";
    private const string PassphraseKey = "passphrase=";

    /// <summary>The network this build was told to join; null when it was told none.</summary>
    /// <param name="why">What the file lacks, when the build has one that names no network.</param>
    public static WifiKnownNetwork? Load(out string why)
    {
        why = string.Empty;
        using Stream? stream = typeof(WifiNetworkFile).Assembly.GetManifestResourceStream(ResourceName);
        if (stream is null)
        {
            return null;
        }

        byte[] text = new byte[stream.Length];
        stream.ReadExactly(text);
        WifiKnownNetwork? network = Read(text, out why);
        Array.Clear(text);
        return network;
    }

    /// <summary>Reads the file's text.</summary>
    /// <param name="why">What the text lacks, when it names no network. It never holds any of the passphrase.</param>
    public static WifiKnownNetwork? Read(ReadOnlySpan<byte> text, out string why)
    {
        byte[]? name = null;
        byte[]? passphrase = null;
        while (text.Length > 0)
        {
            int end = text.IndexOf((byte)'\n');
            ReadOnlySpan<byte> line = end < 0 ? text : text.Slice(0, end);
            text = end < 0 ? default : text.Slice(end + 1);
            if (line.Length > 0 && line[line.Length - 1] == (byte)'\r')
            {
                line = line.Slice(0, line.Length - 1);
            }

            if (Starts(line, NameKey))
            {
                name = line.Slice(NameKey.Length).ToArray();
            }
            else if (Starts(line, PassphraseKey))
            {
                passphrase = line.Slice(PassphraseKey.Length).ToArray();
            }
        }

        if (name is null || name.Length == 0 || name.Length > WpaKeys.LongestName)
        {
            why = name is null ? "the network file names no network" : $"the network file has a name of {name.Length} bytes";
            return null;
        }

        if (passphrase is null || passphrase.Length < WpaKeys.ShortestPassphrase || passphrase.Length > WpaKeys.LongestPassphrase)
        {
            why = passphrase is null ? "the network file has no passphrase" : $"the network file has a passphrase of {passphrase.Length} bytes";
            return null;
        }

        why = string.Empty;
        return new WifiKnownNetwork(name, passphrase);
    }

    private static bool Starts(ReadOnlySpan<byte> line, string key)
    {
        if (line.Length < key.Length)
        {
            return false;
        }

        for (int i = 0; i < key.Length; i++)
        {
            if (line[i] != (byte)key[i])
            {
                return false;
            }
        }

        return true;
    }
}
