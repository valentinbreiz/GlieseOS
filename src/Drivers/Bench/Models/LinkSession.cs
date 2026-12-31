using System;
using System.Collections.Generic;
using System.Globalization;

namespace GlieseOS.Drivers.Bench.Models;

/// <summary>
/// A link between a watch and a phone that took place, played again from the chip's side: what
/// the chip said then is said when the watch has said all it had said before it, and each byte
/// of the watch is compared. The phone was not written with GlieseOS
/// (<c>tests/BluetoothBench/phone.py</c>), and the random numbers of the pairing were the
/// chip's: a kernel that works out the same bytes works out the same keys.
/// </summary>
internal sealed class LinkSession
{
    private readonly List<(char Who, byte[] Bytes, double Microseconds)> _parts = [];

    /// <summary>The part that is under way, and how much of it was said. The watch can be ahead of the chip.</summary>
    private int _watchPart;
    private int _watchPlace;
    private int _chipPart;
    private int _chipPlace;
    private double _silentUntil = -1;

    /// <param name="text">The session as <c>RecordingLine</c> writes it.</param>
    public LinkSession(string text)
    {
        foreach (string line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            _parts.Add(line[0] == 'p'
                ? ('p', [], double.Parse(line.AsSpan(2), CultureInfo.InvariantCulture) * 1000)
                : (line[0], Convert.FromHexString(line.AsSpan(2)), 0));
        }

        _watchPart = Next('w', -1);
    }

    /// <summary>Whether a phone may come yet: what the chip says of one is held back until it may.</summary>
    public Func<bool> PhoneMayCome { get; set; } = static () => true;

    /// <summary>The bytes the watch said as it did then, and where it said another; -1 while it did not.</summary>
    public int Same { get; private set; }

    public int DiffersAt { get; private set; } = -1;

    /// <summary>Whether both sides said all they had said.</summary>
    public bool IsOver => _watchPart >= _parts.Count && _chipPart >= _parts.Count;

    /// <summary>Hears a byte of the watch.</summary>
    public void Hear(byte value)
    {
        if (DiffersAt >= 0)
        {
            return;
        }

        if (_watchPart >= _parts.Count || _parts[_watchPart].Bytes[_watchPlace] != value)
        {
            DiffersAt = Same;
            return;
        }

        Same++;
        if (++_watchPlace == _parts[_watchPart].Bytes.Length)
        {
            _watchPlace = 0;
            _watchPart = Next('w', _watchPart);
        }
    }

    /// <summary>What the chip says next, if it is its turn.</summary>
    /// <param name="now">The time, in microseconds.</param>
    public bool TrySay(double now, out byte value)
    {
        value = 0;
        while (_chipPart < _parts.Count && _chipPart < _watchPart)
        {
            (char who, byte[] bytes, double silent) = _parts[_chipPart];
            if (who == 'w')
            {
                _chipPart++;
                continue;
            }

            if (who == 'p')
            {
                if (_silentUntil < 0)
                {
                    _silentUntil = now + silent;
                }

                if (now < _silentUntil)
                {
                    return false;
                }

                _silentUntil = -1;
                _chipPart++;
                continue;
            }

            // A low energy event whose first parameter says that a link was made.
            if (_chipPlace == 0 && bytes is [4, 0x3E, _, 1, ..] && !PhoneMayCome())
            {
                return false;
            }

            value = bytes[_chipPlace];
            if (++_chipPlace == bytes.Length)
            {
                _chipPlace = 0;
                _chipPart++;
            }

            return true;
        }

        return false;
    }

    private int Next(char who, int after)
    {
        int part = after + 1;
        while (part < _parts.Count && _parts[part].Who != who)
        {
            part++;
        }

        return part;
    }
}
