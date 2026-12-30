// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

namespace PegasiOS.Apps.Interfaces;

/// <summary>
/// The order a folder is listed in, as an app's code names it: the cases of the
/// "folder-order" enum of apps/sdk/wit/pegasi.wit, in that order. Folders come before files in
/// each.
/// </summary>
internal enum FolderOrder
{
    /// <summary>By name, without regard to case.</summary>
    Name,

    /// <summary>The largest files first. Folders, which have no size, by name.</summary>
    Size
}
