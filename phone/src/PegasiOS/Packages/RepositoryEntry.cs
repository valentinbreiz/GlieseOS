// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System.Collections.Generic;

namespace PegasiOS.Packages;

/// <summary>
/// A package as the online repository's list tells of it: what its manifest says, where it is
/// downloaded from, and what it weighs.
/// </summary>
internal sealed class RepositoryEntry
{
    /// <summary>The package's name: the one its manifest has.</summary>
    public required string Name { get; init; }

    /// <summary>The name under the app's tile.</summary>
    public required string DisplayName { get; init; }

    public required string Description { get; init; }

    public required string Author { get; init; }

    public required string Version { get; init; }

    /// <summary>The address the package is downloaded from, in the repository.</summary>
    public required string Link { get; init; }

    /// <summary>The size of the download, in bytes. 0 when the list does not say.</summary>
    public int Size { get; init; }

    /// <summary>
    /// The interfaces of the system the package asks for, as the list says before anything is
    /// downloaded. Null when the list does not say.
    /// </summary>
    public IReadOnlyList<string>? Uses { get; init; }
}
