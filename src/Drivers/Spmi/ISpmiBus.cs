using System;

namespace GlieseOS.Drivers.Spmi;

/// <summary>
/// An SPMI bus, seen from what reads the devices on it: one read at a time, from thread
/// context. It has no write. What sits on such a bus is a power chip, which holds the
/// machine's voltages and its battery's charge. The battery's is the chip's own to see to, and
/// a voltage is asked of the RPM, which shares them out (<c>RpmLink</c>).
/// </summary>
internal interface ISpmiBus
{
    /// <summary>The most bytes one read takes.</summary>
    const int MostBytes = 8;

    /// <summary>The registers of a peripheral: the low byte of an address is a register, the high byte its peripheral.</summary>
    const int PeripheralBytes = 0x100;

    /// <summary>Reads registers that follow each other in one peripheral of a device.</summary>
    /// <param name="slave">The device's number on the bus, 0 to 15.</param>
    /// <param name="address">The first register's address in the device.</param>
    /// <param name="read">Where the bytes land, one to eight; filled only when the result is <see cref="SpmiStatus.Done"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException">No device has that number, or the bytes are too many or not all in one peripheral.</exception>
    SpmiStatus Read(byte slave, ushort address, Span<byte> read);
}
