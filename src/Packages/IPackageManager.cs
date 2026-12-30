// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;
using System.Collections.Generic;

namespace GlieseOS.Packages;

/// <summary>
/// The device's packages as the "packages" interface reaches them: what an online repository
/// offers, what the device has, and installing, removing or opening one. A package is named by
/// the name of its manifest, which the interface checks (<see cref="Apps.AppPackage.IsName"/>)
/// before a manager sees it.
/// </summary>
internal interface IPackageManager
{
    /// <summary>The address of the online repository.</summary>
    string RepositoryUrl { get; }

    /// <summary>
    /// Downloads the repository's list. The device waits for it. The list stays as it was when
    /// it fails.
    /// </summary>
    /// <returns>
    /// <see cref="PackageResult.Done"/>, <see cref="PackageResult.NoNetwork"/>,
    /// <see cref="PackageResult.Unreachable"/> or <see cref="PackageResult.Invalid"/>.
    /// </returns>
    PackageResult Refresh();

    /// <summary>
    /// The packages a package manager shows, by the name under their tile: the ones of the
    /// list read last, each with what the device has of it, then the ones on the device the list
    /// does not have.
    /// </summary>
    IReadOnlyList<PackageInfo> List();

    /// <summary>
    /// Downloads a package of the list, checks it and puts it on the device's storage, in place
    /// of the one of that name: it gets a tile. The device waits for it.
    /// </summary>
    /// <param name="name">The package's name.</param>
    /// <param name="progress">
    /// Called as the install goes, with how far it is in hundredths, from 0 to 100: the
    /// download, the check, then the write. It never goes back. Null when nothing shows it.
    /// </param>
    PackageResult Install(string name, Action<int>? progress);

    /// <summary>Takes a package off the device's storage: its app ends, and its tile goes.</summary>
    /// <returns>
    /// <see cref="PackageResult.Done"/>, <see cref="PackageResult.NotFound"/>,
    /// <see cref="PackageResult.PartOfSystem"/>, <see cref="PackageResult.NoStorage"/> or
    /// <see cref="PackageResult.Failed"/>.
    /// </returns>
    PackageResult Remove(string name);

    /// <summary>Shows the app of a package the device has, once the code that asked has returned.</summary>
    /// <returns><see cref="PackageResult.Done"/> or <see cref="PackageResult.NotFound"/>.</returns>
    PackageResult Open(string name);

    /// <summary>
    /// Shows the app that opens a file, with that file, once the code that asked has returned:
    /// the app of the first package whose manifest names the ending of the file's name, the
    /// packages the device comes with first.
    /// </summary>
    /// <param name="path">The file's path on the device's volume, which the caller checked is a file's.</param>
    /// <returns>False when no package opens such a file.</returns>
    bool OpenFile(string path);
}
