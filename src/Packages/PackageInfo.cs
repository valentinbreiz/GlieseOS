// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System.Collections.Generic;

namespace GlieseOS.Packages;

/// <summary>
/// A package as a package manager's screen shows it: what the repository's list says of it,
/// and what the device has of it. The "package-info" record of apps/sdk/wit/pegasi.wit.
/// </summary>
internal sealed class PackageInfo
{
    public required string Name { get; init; }

    /// <summary>The name under the app's tile.</summary>
    public required string DisplayName { get; init; }

    public required string Description { get; init; }

    public required string Author { get; init; }

    /// <summary>The version the repository offers. Empty for a package its list does not have.</summary>
    public required string Version { get; init; }

    /// <summary>The version the device has. Empty when it has none.</summary>
    public required string InstalledVersion { get; init; }

    public required PackageState State { get; init; }

    /// <summary>
    /// The size of the package, in bytes: of its download for one the repository lists, of
    /// its file on the device otherwise. 0 when it is not known.
    /// </summary>
    public required int Size { get; init; }

    /// <summary>The interfaces of the system the package asks for: everything its app can do outside its own screen.</summary>
    public required IReadOnlyList<string> Uses { get; init; }
}
