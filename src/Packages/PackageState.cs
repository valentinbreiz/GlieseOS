// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

namespace GlieseOS.Packages;

/// <summary>
/// What the device has of a package, as the "packages" interface tells an app. The order is the
/// one of the interface's enum: a state crosses to an app as its place here.
/// </summary>
internal enum PackageState
{
    /// <summary>The repository has it, and the device does not.</summary>
    Available,

    /// <summary>It is on the device's storage: it has a tile, and can be removed.</summary>
    Installed,

    /// <summary>It is part of the kernel's image: the device comes with it, and keeps it.</summary>
    BuiltIn
}
