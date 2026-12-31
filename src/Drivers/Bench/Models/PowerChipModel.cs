using System;
using System.Collections.Generic;
using GlieseOS.Drivers.Spmi;

namespace GlieseOS.Drivers.Bench.Models;

/// <summary>
/// A model of the watch's power chip, as far as its registers are used: a watch on its charger,
/// its battery at 4319 mV as the bootloader said of one. The registers that name the chip's
/// model and revision, and those of the charger's paths, hold made-up numbers. It takes a write
/// to the pin that lets the vibrator's chip run, to the reason of a restart, and to nothing else.
/// </summary>
internal sealed class PowerChipModel
{
    /// <summary>The peripherals the model has: the chip's name, the keys, the charger's four, the gauge, the memory that has the reason of a restart, the one that has the battery's resistor, the one nothing uses, pin 13.</summary>
    public static readonly byte[] Peripherals = [0x01, 0x13, 0x26, 0x27, 0x28, 0x29, 0x4F, 0x71, 0x77, 0x86, Pin];

    /// <summary>Pin 13, and the registers of it that take a write.</summary>
    public const byte Pin = 0x94;
    private const ushort FirstWritten = 0x9440;
    private const ushort LastWritten = 0x9446;

    /// <summary>The byte that has the reason of a restart, whose lowest bit is something else's.</summary>
    public const ushort RestartReason = 0x7148;

    /// <summary>The bytes of the memory nothing uses.</summary>
    public const ushort SpareMemory = 0x8640;
    public const int SpareMemoryBytes = 128;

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
        [0x7144] = 0x04,
        [RestartReason] = 0x01,
        [0x7745] = 38,
        [0x7746] = 0x00,
        [0x9404] = 0x10,
        [0x9405] = 0x10,
        [0x9440] = 0x00,
        [0x9441] = 0x00,
        [0x9442] = 0x04,
        [0x9443] = 0x00,
        [0x9444] = 0x00,
        [0x9445] = 0x01,
        [0x9446] = 0x00,
    };

    /// <summary>How the chip answers at an address, where it does not answer well.</summary>
    public Dictionary<ushort, SpmiStatus> Refusals { get; } = [];

    /// <summary>Called once a register was written.</summary>
    public Action? Changed { get; set; }

    /// <summary>Called with the reason of a restart once it was written.</summary>
    public Action<byte>? ReasonWritten { get; set; }

    /// <summary>The same for a write.</summary>
    public Dictionary<ushort, SpmiStatus> WriteRefusals { get; } = [];

    public PowerChipModel(BenchLedger ledger)
    {
        _ledger = ledger;
        for (ushort address = SpareMemory; address < SpareMemory + SpareMemoryBytes; address++)
        {
            _registers[address] = 0;
        }

        // What it is, its version, and how long it is, in parts of 32 bytes.
        _registers[SpareMemory] = 0x01;
        _registers[SpareMemory + 1] = 0x01;
        _registers[SpareMemory + 4] = SpareMemoryBytes / 32;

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

    /// <summary>Presses the crown, whose key is the chip's, or lets it go.</summary>
    public void PressCrown(bool down)
    {
        _registers[0x1310] = (byte)(down ? 0x80 : 0x00);
    }

    /// <summary>Whether pin 13 is on, an output, high and at 1.8 V: the vibrator's chip runs.</summary>
    public bool PinIsHigh => (_registers[0x9446] & 0x80) != 0 && _registers[0x9440] == 1 && _registers[0x9444] == 0x80 && _registers[0x9441] == 1 && (_registers[0x9445] & 3) != 0;

    public void Write(ushort address, byte value)
    {
        if (address is (< FirstWritten or > LastWritten) and not RestartReason)
        {
            _ledger.Violation($"power chip: write of 0x{value:X2} to 0x{address:X4}");
            return;
        }

        _registers[address] = value;
        Changed?.Invoke();
        if (address == RestartReason)
        {
            ReasonWritten?.Invoke(value);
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
