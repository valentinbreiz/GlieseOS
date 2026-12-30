// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

namespace GlieseOS.Packages;

/// <summary>
/// What became of a request on the device's packages, as the "packages" interface tells an app.
/// The order is the one of the interface's enum: a result crosses to an app as its place here.
/// The kernel's log says more when it knows more.
/// </summary>
internal enum PackageResult
{
    Done,

    /// <summary>The device has no network: no device, or no address for the one it has.</summary>
    NoNetwork,

    /// <summary>The repository was not reached, or did not answer with what was asked for.</summary>
    Unreachable,

    /// <summary>
    /// What the repository gave is not what it should be: a list that is no list, a package
    /// that is no package, that is not the one the list tells of, or whose code is not valid.
    /// </summary>
    Invalid,

    /// <summary>No package has that name: in the list, to install one, or on the device, to remove or open one.</summary>
    NotFound,

    /// <summary>The package is part of the kernel's image: it is neither installed nor removed.</summary>
    PartOfSystem,

    /// <summary>The device's storage has no volume ready: a package is installed on it.</summary>
    NoStorage,

    /// <summary>The volume refused.</summary>
    Failed
}
