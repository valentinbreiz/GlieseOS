using System;

namespace GlieseOS.Drivers.Spmi;

/// <summary>How the driver of a device on an SPMI bus reaches it: the access object of its node.</summary>
internal sealed class SpmiAccess
{
    private readonly ISpmiBus _bus;
    private readonly byte _slave;

    /// <param name="bus">The bus the device is on.</param>
    /// <param name="slave">The device's number there.</param>
    public SpmiAccess(ISpmiBus bus, byte slave)
    {
        _bus = bus;
        _slave = slave;
    }

    /// <summary>Reads registers that follow each other in one peripheral, as <see cref="ISpmiBus.Read"/> does.</summary>
    public SpmiStatus Read(ushort address, Span<byte> read)
    {
        return _bus.Read(_slave, address, read);
    }

    /// <summary>Whether an address is this processor's to write to, as <see cref="ISpmiBus.Owns"/> says.</summary>
    public bool Owns(ushort address)
    {
        return _bus.Owns(_slave, address);
    }

    /// <summary>Writes a register, where <see cref="ISpmiBus.Write"/> lets it be written.</summary>
    public SpmiStatus Write(ushort address, byte value)
    {
        return _bus.Write(_slave, address, value);
    }
}
