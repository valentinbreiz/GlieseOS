using System.Collections.Generic;
using GlieseOS.Drivers.Spmi;

namespace GlieseOS.Drivers.Bench.Models;

/// <summary>
/// A model of the watch's power chip, as far as its registers are read: a watch on its charger,
/// its battery at 4319 mV as the bootloader said of one. The registers that name the chip's
/// model and revision, and those of the charger's paths, hold made-up numbers.
/// </summary>
internal sealed class PowerChipModel
{
    /// <summary>The peripherals the model has: the chip's name, the keys, the charger's four, the gauge, the memory that has the battery's resistor.</summary>
    public static readonly byte[] Peripherals = [0x01, 0x13, 0x26, 0x27, 0x28, 0x29, 0x4F, 0x77];

    private readonly BenchLedger _ledger;

    /// <summary>The registers, by their address. One that is not here is one no driver has a reason to read.</summary>
    private readonly Dictionary<ushort, byte> _registers = new()
    {
        [0x0102] = 0x00,
        [0x0103] = 0x02,
        [0x0104] = 0x51,
        [0x0105] = 0x7E,
        [0x1305] = 0x09,
        [0x1310] = 0x00,
        [0x2606] = 0x04,
        [0x270B] = 0xA1,
        [0x280C] = 0x00,
        [0x2910] = 0x11,
        [0x4F08] = 0x80,
        [0x4F09] = 0x00,
        [0x4F0A] = 0x03,
        [0x4F46] = 0x80,
        [0x7745] = 38,
        [0x7746] = 0x00,
    };

    /// <summary>How the chip answers at an address, where it does not answer well.</summary>
    public Dictionary<ushort, SpmiStatus> Refusals { get; } = [];

    public PowerChipModel(BenchLedger ledger)
    {
        _ledger = ledger;

        // 4319 mV and 60 mA into the battery; when it was turned on, 4301 mV and 12 mA out of it.
        SetMeasure(0x4FA0, 0x56AF, 0xFC29);
        SetMeasure(0x4F70, 0x5652, 0x00C5);
    }

    public byte this[ushort address]
    {
        get => _registers[address];
        set => _registers[address] = value;
    }

    /// <summary>Sets a measure of the gauge: a voltage, another between, which nothing should take for the first, then a current.</summary>
    public void SetMeasure(ushort address, ushort voltage, ushort current)
    {
        ushort[] words = [voltage, 0x1234, current];
        for (int i = 0; i < words.Length; i++)
        {
            _registers[(ushort)(address + (2 * i))] = (byte)words[i];
            _registers[(ushort)(address + (2 * i) + 1)] = (byte)(words[i] >> 8);
        }
    }

    public byte Read(ushort address)
    {
        if (_registers.TryGetValue(address, out byte value))
        {
            return value;
        }

        _ledger.Violation($"power chip: read of 0x{address:X4}, which the bench has no model of");
        return 0;
    }
}
