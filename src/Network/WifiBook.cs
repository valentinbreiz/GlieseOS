using System;
using System.Collections.Generic;
using System.Text;
using GlieseOS.Drivers.Wifi;
using GlieseOS.Drivers.Wifi.Wpa;
using GlieseOS.Storage;

namespace GlieseOS.Network;

/// <summary>
/// The WiFi networks the device knows: the ones it joined, which it joins again by itself. They
/// are kept on its storage, in <see cref="FilePath"/>, a line a network: its name, then the key
/// its password gave, both in hexadecimal, since a name can be any bytes. The password is not
/// kept: the key opens that network alone, and does not tell the words it was made of.
/// </summary>
internal sealed class WifiBook
{
    public const string FilePath = "/System/WiFi.txt";

    /// <summary>The most networks the device knows: past it, the one it has known the longest is forgotten.</summary>
    public const int Most = 32;

    private const string Folder = "/System";
    private const string Open = "open";

    /// <summary>The largest file the kernel reads: more than its lines take.</summary>
    private const int MaxFileBytes = 8192;

    private readonly IFileStore _storage;
    private readonly List<WifiKnownNetwork> _networks = [];

    /// <summary>The networks, the one known the longest first.</summary>
    public IReadOnlyList<WifiKnownNetwork> Networks => _networks;

    public WifiBook(IFileStore storage)
    {
        _storage = storage;
    }

    /// <summary>Reads the networks the storage keeps. A storage with no volume or no file keeps none.</summary>
    /// <returns>How many lines name no network, and were passed over.</returns>
    public int Load()
    {
        _networks.Clear();
        if (_storage.State != StorageState.Ready || _storage.ReadFile(FilePath, MaxFileBytes, out byte[] bytes) != FileResult.Done)
        {
            return 0;
        }

        int passedOver = 0;
        string[] lines = Encoding.UTF8.GetString(bytes).Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].Trim();
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            if (Read(line) is WifiKnownNetwork network && Find(network.Name) is null && _networks.Count < Most)
            {
                _networks.Add(network);
            }
            else
            {
                passedOver++;
            }
        }

        return passedOver;
    }

    /// <summary>The network of that name, null when the device does not know it.</summary>
    public WifiKnownNetwork? Find(ReadOnlySpan<byte> name)
    {
        for (int i = 0; i < _networks.Count; i++)
        {
            if (name.SequenceEqual(_networks[i].Name))
            {
                return _networks[i];
            }
        }

        return null;
    }

    /// <summary>Knows a network from now on, in the place of the one of its name.</summary>
    /// <returns>Whether the storage keeps it.</returns>
    public bool Add(WifiKnownNetwork network)
    {
        if (Find(network.Name) is WifiKnownNetwork before)
        {
            _networks.Remove(before);
        }
        else if (_networks.Count == Most)
        {
            _networks.RemoveAt(0);
        }

        _networks.Add(network);
        return Save();
    }

    /// <summary>Forgets a network. Nothing for one the device does not know.</summary>
    /// <returns>Whether the storage keeps that.</returns>
    public bool Remove(ReadOnlySpan<byte> name)
    {
        return Find(name) is not WifiKnownNetwork known || (_networks.Remove(known) && Save());
    }

    /// <summary>Writes the networks on the storage, in a folder of the system that is made the first time.</summary>
    private bool Save()
    {
        if (_storage.State != StorageState.Ready)
        {
            return false;
        }

        StringBuilder text = new();
        text.Append("# The WiFi networks this device knows: the name of each, and its key, in hexadecimal.\n");
        for (int i = 0; i < _networks.Count; i++)
        {
            WifiKnownNetwork network = _networks[i];
            text.Append($"{Convert.ToHexString(network.Name)} {(network.IsOpen ? Open : Convert.ToHexString(network.Key()))}\n");
        }

        byte[] bytes = Encoding.UTF8.GetBytes(text.ToString());
        FileResult result = _storage.WriteFile(FilePath, bytes);
        if (result == FileResult.NotFound)
        {
            FileResult folder = _storage.CreateFolder(Folder);
            result = folder is FileResult.Done or FileResult.AlreadyExists ? _storage.WriteFile(FilePath, bytes) : folder;
        }

        return result == FileResult.Done;
    }

    /// <summary>The network a line names, null when it names none.</summary>
    private static WifiKnownNetwork? Read(string line)
    {
        int space = line.IndexOf(' ');
        if (space < 0)
        {
            return null;
        }

        byte[] name = Bytes(line.AsSpan(0, space));
        string rest = line.Substring(space + 1);
        if (name.Length is 0 or > WpaKeys.LongestName)
        {
            return null;
        }

        if (rest == Open)
        {
            return new WifiKnownNetwork(name, []);
        }

        byte[] key = Bytes(rest);
        return key.Length == WpaKeys.MasterLength ? WifiKnownNetwork.WithKey(name, key) : null;
    }

    /// <summary>The bytes a text gives in hexadecimal, none when it is something else.</summary>
    private static byte[] Bytes(ReadOnlySpan<char> text)
    {
        if (text.Length % 2 != 0)
        {
            return [];
        }

        byte[] bytes = new byte[text.Length / 2];
        for (int i = 0; i < text.Length; i++)
        {
            int digit = text[i] switch
            {
                >= '0' and <= '9' => text[i] - '0',
                >= 'A' and <= 'F' => text[i] - 'A' + 10,
                >= 'a' and <= 'f' => text[i] - 'a' + 10,
                _ => -1
            };
            if (digit < 0)
            {
                return [];
            }

            bytes[i / 2] = (byte)((bytes[i / 2] << 4) | digit);
        }

        return bytes;
    }
}
