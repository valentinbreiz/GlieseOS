using System;

namespace GlieseOS.Drivers.Bluetooth.Link;

/// <summary>What a phone may do with an attribute.</summary>
[Flags]
internal enum GattAccess
{
    None = 0,
    Read = 1,
    Write = 2,

    /// <summary>Either only once the link is encrypted, with a key made with the code the watch showed.</summary>
    Trusted = 4,
}
