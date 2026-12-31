using System.Collections.Generic;
using GlieseOS.Drivers.Spmi;

namespace GlieseOS.Drivers.Bench.Models;

/// <summary>
/// A model of the half of the watch's power chip that has its low-dropout lines, as far as they
/// are read: the one that is always on, those of the WiFi chip's bus and of the vibrator's chip,
/// which the boot firmware leaves on, and the one of the crown's laser, off until the RPM turns it on. The bytes that
/// name a line's kind are made up.
/// </summary>
internal sealed class PowerLinesModel
{
    /// <summary>The peripherals the model has: lines 17, 19, 21 and 28.</summary>
    public static readonly byte[] Peripherals = [0x50, 0x52, 0x54, 0x5B];

    private const ushort WifiLine = 0x5000;
    private const ushort VibratorLine = 0x5200;
    private const ushort KnownLine = 0x5400;
    private const ushort LaserLine = 0x5B00;
    private const uint WifiNumber = 17;
    private const uint VibratorNumber = 19;
    private const uint LaserNumber = 28;

    private readonly BenchLedger _ledger;
    private readonly Dictionary<ushort, byte> _registers = [];

    public PowerLinesModel(BenchLedger ledger)
    {
        _ledger = ledger;
        Set(WifiLine, 1800, on: true);
        Set(VibratorLine, 1800, on: true);
        Set(KnownLine, 1800, on: true);
        Set(LaserLine, 0, on: false);
    }

    /// <summary>How the chip answers at an address, where it does not answer well.</summary>
    public Dictionary<ushort, SpmiStatus> Refusals { get; } = [];

    /// <summary>Whether the crown's laser has its voltage.</summary>
    public bool LaserIsOn => IsOn(LaserLine);

    /// <summary>Whether the bus of the WiFi chip has its voltage.</summary>
    public bool WifiIsOn => IsOn(WifiLine);

    /// <summary>Whether the vibrator's chip has its voltage.</summary>
    public bool VibratorIsOn => IsOn(VibratorLine);

    /// <summary>Does what the RPM was asked.</summary>
    public void Turn(uint line, uint microvolts, bool on)
    {
        if (line is WifiNumber or VibratorNumber or LaserNumber)
        {
            Set(line switch { WifiNumber => WifiLine, VibratorNumber => VibratorLine, _ => LaserLine }, (int)(microvolts / 1000), on);
        }
    }

    private bool IsOn(ushort line)
    {
        return (_registers[(ushort)(line + 0x46)] & 0x80) != 0;
    }

    public byte Read(ushort address)
    {
        if (_registers.TryGetValue(address, out byte value))
        {
            return value;
        }

        _ledger.Violation($"power lines: read of 0x{address:X4}, which the bench has no model of");
        return 0;
    }

    private void Set(ushort line, int millivolts, bool on)
    {
        _registers[(ushort)(line + 0x04)] = 0x21;
        _registers[(ushort)(line + 0x05)] = 0x71;
        _registers[(ushort)(line + 0x08)] = (byte)(on ? 0x80 : 0x00);
        _registers[(ushort)(line + 0x40)] = (byte)millivolts;
        _registers[(ushort)(line + 0x41)] = (byte)(millivolts >> 8);
        _registers[(ushort)(line + 0x46)] = (byte)(on ? 0x80 : 0x00);
    }
}
