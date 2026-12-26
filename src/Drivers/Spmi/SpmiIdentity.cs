using System;
using Cosmos.Kernel.HAL.DriverKit;

namespace GlieseOS.Drivers.Spmi;

/// <summary>
/// The identity of a device on an SPMI bus, for Cosmos's driver kit, which has no SPMI bus of
/// its own: the bus it sits on, its number there and the strings drivers match on. Path is
/// <c>spmi:bus-number</c>.
/// </summary>
internal sealed class SpmiIdentity : DeviceIdentity
{
    private readonly string[] _compatible;

    /// <param name="bus">The bus's name, the address of its controller's node.</param>
    /// <param name="slave">The device's number on the bus.</param>
    /// <param name="compatible">The strings drivers match on, at least one, most specific first.</param>
    /// <exception cref="ArgumentException"><paramref name="compatible"/> is empty.</exception>
    public SpmiIdentity(string bus, byte slave, string[] compatible)
    {
        if (compatible.Length == 0)
        {
            throw new ArgumentException("An SPMI identity carries at least one compatible string.", nameof(compatible));
        }

        Address = $"{bus}-{slave:x}";
        _compatible = compatible;
    }

    /// <inheritdoc/>
    public override string BusName => "spmi";

    /// <inheritdoc/>
    public override string Address { get; }

    /// <summary>True when <paramref name="value"/> is one of the compatible strings.</summary>
    public bool IsCompatible(string value)
    {
        for (int i = 0; i < _compatible.Length; i++)
        {
            if (string.Equals(_compatible[i], value, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <inheritdoc/>
    public override string Describe()
    {
        return $"compatible {string.Join(", ", _compatible)}";
    }
}
