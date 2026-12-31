using System;
using System.Collections.Generic;
using GlieseOS.Drivers.Wifi;

namespace GlieseOS.Network;

/// <summary>
/// Makes the list a user chooses a network in out of what the chip heard: each name once, with
/// its nearest access point's signal, the network the device is on first, then the ones it
/// knows, then the others, each by how strong it is heard. A network that hides its name has
/// none to choose it by, and is left out.
/// </summary>
internal sealed class WifiChoices
{
    /// <summary>The names seen since the device started: a name's number is its place, from 1.</summary>
    private readonly List<byte[]> _names = [];

    /// <summary>The number of a name, given the first time it is seen.</summary>
    public int IdOf(byte[] name)
    {
        for (int i = 0; i < _names.Count; i++)
        {
            if (name.AsSpan().SequenceEqual(_names[i]))
            {
                return i + 1;
            }
        }

        _names.Add(name);
        return _names.Count;
    }

    /// <summary>The name of that number, null when no name has it.</summary>
    public byte[]? NameOf(int id)
    {
        return id > 0 && id <= _names.Count ? _names[id - 1] : null;
    }

    /// <param name="heard">What the chip heard, the strongest first.</param>
    /// <param name="on">The access point the device is on, null for none: a look does not always hear it.</param>
    /// <param name="isKnown">Whether the device knows the network of a name.</param>
    public List<WifiChoice> Of(IReadOnlyList<WifiNetwork> heard, WifiNetwork? on, Func<byte[], bool> isKnown)
    {
        List<WifiNetwork> nearest = [];
        List<WifiAccess> access = [];
        if (on is not null)
        {
            Take(on, nearest, access);
        }

        for (int i = 0; i < heard.Count; i++)
        {
            Take(heard[i], nearest, access);
        }

        List<WifiChoice> known = [];
        List<WifiChoice> others = [];
        for (int i = 0; i < nearest.Count; i++)
        {
            byte[] name = nearest[i].NameBytes;
            bool knows = isKnown(name);
            WifiChoice choice = new()
            {
                Id = IdOf(name),
                NameBytes = name,
                Signal = nearest[i].Signal,
                Access = access[i],
                IsKnown = knows
            };
            (knows || (i == 0 && on is not null) ? known : others).Add(choice);
        }

        known.AddRange(others);
        return known;
    }

    /// <summary>Keeps an access point's network, or what this access point adds to it.</summary>
    private static void Take(WifiNetwork network, List<WifiNetwork> nearest, List<WifiAccess> access)
    {
        if (network.Name.Length == 0)
        {
            return;
        }

        WifiAccess asks = network.Security switch
        {
            WifiSecurity.Open => WifiAccess.Open,
            WifiSecurity.Wpa2 or WifiSecurity.Wpa2OrWpa3 => WifiAccess.Password,
            _ => WifiAccess.Other
        };
        for (int i = 0; i < nearest.Count; i++)
        {
            if (nearest[i].NameBytes.AsSpan().SequenceEqual(network.NameBytes))
            {
                // Of access points that say the same name and ask for other things, the password's is
                // the network: an open one beside it may be anybody's.
                if (asks == WifiAccess.Password || access[i] == WifiAccess.Other)
                {
                    access[i] = asks;
                }

                return;
            }
        }

        nearest.Add(network);
        access.Add(asks);
    }
}
