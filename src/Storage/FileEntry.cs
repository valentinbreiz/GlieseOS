// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

namespace GlieseOS.Storage;

/// <summary>What a folder of the device's storage holds under one name: a folder or a file.</summary>
internal sealed class FileEntry
{
    /// <summary>The entry's name in its folder.</summary>
    public string Name { get; }

    /// <summary>True for a folder, false for a file.</summary>
    public bool IsFolder { get; }

    /// <summary>A file's size in bytes. 0 for a folder.</summary>
    public ulong Size { get; }

    public FileEntry(string name, bool isFolder, ulong size)
    {
        Name = name;
        IsFolder = isFolder;
        Size = size;
    }
}
