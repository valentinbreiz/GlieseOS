// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace GlieseOS.Storage;

/// <summary>
/// The device's storage as the "storage" interface reaches it: one volume, its folders and its
/// files. A path names a place of that volume and nothing outside it. The interface checks
/// every path an app gives (<see cref="FilePath.IsValid"/>) before a store sees it.
/// </summary>
internal interface IFileStore
{
    /// <summary>What the storage is ready for now.</summary>
    StorageState State { get; }

    /// <summary>
    /// Lays a volume on a blank disk, with the device's folders in it, and mounts it. A disk in
    /// any other state is left as it is.
    /// </summary>
    /// <returns>
    /// <see cref="FileResult.Done"/>, <see cref="FileResult.NotReady"/> when the disk is not
    /// blank, or <see cref="FileResult.Failed"/>.
    /// </returns>
    FileResult SetUp();

    /// <summary>Reads all a folder holds, in the order the volume keeps it.</summary>
    /// <param name="path">The folder's path.</param>
    /// <param name="entries">Takes the entries.</param>
    /// <returns>
    /// <see cref="FileResult.Done"/>, <see cref="FileResult.NotFound"/> when no folder has that
    /// path, <see cref="FileResult.NotReady"/> or <see cref="FileResult.Failed"/>.
    /// </returns>
    FileResult ReadFolder(string path, List<FileEntry> entries);

    /// <summary>Whether something has that path, and what: a folder, or a file of a size.</summary>
    /// <param name="path">The path. The root is a folder.</param>
    /// <param name="entry">Takes what has the path. Null unless the answer is true.</param>
    /// <returns>False when nothing has the path, and when the storage has no volume ready.</returns>
    bool TryStat(string path, [NotNullWhen(true)] out FileEntry? entry);

    /// <summary>Makes an empty folder. The folder it goes in must be there.</summary>
    /// <returns>
    /// <see cref="FileResult.Done"/>, <see cref="FileResult.AlreadyExists"/>,
    /// <see cref="FileResult.NotFound"/> when the folder it would be in is not there,
    /// <see cref="FileResult.BadPath"/> for a name the volume does not keep as it is written,
    /// <see cref="FileResult.NotReady"/> or <see cref="FileResult.Failed"/>.
    /// </returns>
    FileResult CreateFolder(string path);

    /// <summary>Deletes a file, or a folder with all it holds.</summary>
    /// <param name="path">The entry's path. The interface answers for the root itself: a store is not asked.</param>
    /// <returns>
    /// <see cref="FileResult.Done"/>, <see cref="FileResult.NotFound"/>,
    /// <see cref="FileResult.NotReady"/>, or <see cref="FileResult.Failed"/>, which may leave
    /// a part of what the folder held.
    /// </returns>
    FileResult Delete(string path);

    /// <summary>Gives a file or a folder another name, in the folder it is in.</summary>
    /// <param name="path">The entry's path. The interface answers for the root itself: a store is not asked.</param>
    /// <param name="name">The new name, which <see cref="FilePath.IsName"/> accepted.</param>
    /// <returns>
    /// <see cref="FileResult.Done"/>, <see cref="FileResult.NotFound"/>,
    /// <see cref="FileResult.AlreadyExists"/> when something else in the folder has that name,
    /// <see cref="FileResult.BadPath"/> for a name the volume does not keep as it is written,
    /// <see cref="FileResult.NotReady"/> or <see cref="FileResult.Failed"/>.
    /// </returns>
    FileResult Rename(string path, string name);

    /// <summary>
    /// Reads all a file holds: for the kernel's own files, and for an app's texts, which the
    /// "storage" interface checks are texts.
    /// </summary>
    /// <param name="path">The file's path.</param>
    /// <param name="maxBytes">The most bytes the caller takes: a larger file is not read.</param>
    /// <param name="bytes">Takes what the file holds. Empty unless the answer is <see cref="FileResult.Done"/>.</param>
    /// <returns>
    /// <see cref="FileResult.Done"/>, <see cref="FileResult.NotFound"/> when no file has that
    /// path, <see cref="FileResult.TooLarge"/> for a file larger than the caller takes,
    /// <see cref="FileResult.NotReady"/>, or <see cref="FileResult.Failed"/>.
    /// </returns>
    FileResult ReadFile(string path, int maxBytes, out byte[] bytes);

    /// <summary>
    /// Writes a file, in place of the file that has that path. The folder it goes in must be
    /// there.
    /// </summary>
    /// <returns>
    /// <see cref="FileResult.Done"/>, <see cref="FileResult.NotFound"/> when the folder it
    /// would be in is not there, <see cref="FileResult.AlreadyExists"/> when a folder has
    /// that path, <see cref="FileResult.BadPath"/> for a name the volume does not keep as it
    /// is written, <see cref="FileResult.NotReady"/>, or <see cref="FileResult.Failed"/>,
    /// which leaves no part of the file.
    /// </returns>
    FileResult WriteFile(string path, ReadOnlySpan<byte> bytes);
}
