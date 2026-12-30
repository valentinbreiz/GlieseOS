// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using PegasiOS.Sdk;

namespace Files;

/// <summary>What the folder shown holds under one name, with what its row says of it.</summary>
internal sealed class Entry
{
    public string Name { get; }

    public bool IsFolder { get; }

    /// <summary>A file's size, in bytes. 0 for a folder.</summary>
    public ulong Size { get; }

    /// <summary>What the entry is, in a word: "Folder", "Picture".</summary>
    public string Kind { get; }

    /// <summary>The picture of the system on the left of its row.</summary>
    public RowIcon Icon { get; }

    /// <summary>What the right of its row says: a file's size, and nothing for a folder.</summary>
    public string Detail { get; }

    public Entry(FolderEntry entry)
    {
        Name = entry.Name;
        IsFolder = entry.Folder;
        Size = entry.Size;
        Detail = entry.Folder ? string.Empty : TextFormats.Size(entry.Size);

        int kind = entry.Folder ? EntryKinds.Folder : EntryKinds.OfFile(entry.Name);
        Kind = EntryKinds.Name(kind);
        Icon = EntryKinds.Icon(kind);
    }
}
