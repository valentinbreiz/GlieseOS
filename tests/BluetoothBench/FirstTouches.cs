using System.Collections.Generic;
using GlieseOS.Drivers;

namespace GlieseOS.Tests;

/// <summary>
/// The registers of a pin controller, with the last stage the drivers had named when each pin
/// was first touched. A pin the watch does not let the kernel touch stops it, and the last
/// stage on the panel is then all there is to say which one it was.
/// </summary>
internal sealed class FirstTouches : IRegisters
{
    private const uint PinBytes = 0x1000;

    private readonly IRegisters _pins;
    private readonly ListLog _log;
    private readonly Dictionary<uint, string> _stages = [];

    public FirstTouches(IRegisters pins, ListLog log)
    {
        _pins = pins;
        _log = log;
    }

    /// <summary>The stage a pin was first touched in; empty for one that never was.</summary>
    public string this[uint pin] => _stages.TryGetValue(pin, out string? stage) ? stage : string.Empty;

    /// <inheritdoc/>
    public uint Read32(uint offset)
    {
        Note(offset);
        return _pins.Read32(offset);
    }

    /// <inheritdoc/>
    public void Write32(uint offset, uint value)
    {
        Note(offset);
        _pins.Write32(offset, value);
    }

    private void Note(uint offset)
    {
        _stages.TryAdd(offset / PinBytes, _log.Lines.Count == 0 ? string.Empty : _log.Lines[^1]);
    }
}
