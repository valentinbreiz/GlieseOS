// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

namespace GlieseOS.Storage;

/// <summary>
/// What became of a request on the device's storage, as the "storage" interface tells an app.
/// The order is the one of the interface's enum: a result crosses to an app as its place here.
/// </summary>
internal enum FileResult
{
    Done,

    /// <summary>Nothing has that path, or the folder it would be in is not there.</summary>
    NotFound,

    /// <summary>Something has that path already.</summary>
    AlreadyExists,

    /// <summary>
    /// The text is not a path of the volume (see <see cref="FilePath"/>), names its root where
    /// a root cannot be, or ends with a name the volume does not keep as it is written.
    /// </summary>
    BadPath,

    /// <summary>The storage is not in the state the request needs (see <see cref="StorageState"/>).</summary>
    NotReady,

    /// <summary>The volume or the disk refused. The kernel's log says why when it knows.</summary>
    Failed,

    /// <summary>The file, or the text to write, is larger than the request takes.</summary>
    TooLarge,

    /// <summary>The file holds something else than a text in UTF-8.</summary>
    NotText,

    /// <summary>No app of the device opens a file whose name ends that way.</summary>
    NoApp
}
