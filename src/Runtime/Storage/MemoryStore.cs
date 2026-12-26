using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace GlieseOS.Runtime.Storage;

/// <summary>
/// The apps' storage, in the watch's memory. The kernel has no driver for the watch's own
/// storage, and touches nothing of it: what is kept here is gone once the watch restarts. It
/// holds folders and files as PegasiOS's volume does, with the same folders at the start and
/// the same names refused, so that an app sees no difference.
/// </summary>
internal sealed class MemoryStore : IFileStore
{
    /// <summary>The most the files take together, in megabytes: the memory they are in is the kernel's too.</summary>
    public const int MaxMegabytes = 32;

    private const long MaxBytes = MaxMegabytes * 1024L * 1024L;

    /// <summary>The characters FAT keeps in no name. "/" and "\" are not in a name of a path either.</summary>
    private const string FatReservedCharacters = "\"*:<>?|";

    /// <summary>The folders the storage starts with.</summary>
    private static readonly string[] s_folders = ["Documents", "Downloads", "Music", "Pictures", "Videos"];

    private readonly StoreNode _root = new(string.Empty, true);

    /// <summary>What the files hold together, in bytes.</summary>
    private long _used;

    public StorageState State => StorageState.Ready;

    public MemoryStore()
    {
        for (int i = 0; i < s_folders.Length; i++)
        {
            _root.Children?.Add(new StoreNode(s_folders[i], true));
        }
    }

    /// <summary>There is nothing to set up.</summary>
    public FileResult SetUp()
    {
        return FileResult.NotReady;
    }

    public FileResult ReadFolder(string path, List<FileEntry> entries)
    {
        List<StoreNode>? children = Find(path)?.Children;
        if (children is null)
        {
            return FileResult.NotFound;
        }

        for (int i = 0; i < children.Count; i++)
        {
            entries.Add(EntryOf(children[i]));
        }

        return FileResult.Done;
    }

    public bool TryStat(string path, [NotNullWhen(true)] out FileEntry? entry)
    {
        StoreNode? node = Find(path);
        entry = node is null ? null : EntryOf(node);
        return entry is not null;
    }

    public FileResult CreateFolder(string path)
    {
        if (Find(path) is not null)
        {
            return FileResult.AlreadyExists;
        }

        string name = FilePath.Name(path);
        if (!IsFatName(name))
        {
            return FileResult.BadPath;
        }

        List<StoreNode>? folder = Find(FilePath.Parent(path))?.Children;
        if (folder is null)
        {
            return FileResult.NotFound;
        }

        folder.Add(new StoreNode(name, true));
        return FileResult.Done;
    }

    public FileResult Delete(string path)
    {
        if (path == FilePath.Root)
        {
            return FileResult.BadPath;
        }

        StoreNode? node = Find(path);
        List<StoreNode>? folder = Find(FilePath.Parent(path))?.Children;
        if (node is null || folder is null)
        {
            return FileResult.NotFound;
        }

        folder.Remove(node);
        _used -= SizeOf(node);
        return FileResult.Done;
    }

    public FileResult Rename(string path, string name)
    {
        if (path == FilePath.Root)
        {
            return FileResult.BadPath;
        }

        StoreNode? node = Find(path);
        List<StoreNode>? folder = Find(FilePath.Parent(path))?.Children;
        if (node is null || folder is null)
        {
            return FileResult.NotFound;
        }

        if (!IsFatName(name))
        {
            return FileResult.BadPath;
        }

        // Its own name, with other capitals, is free for it.
        StoreNode? other = Child(folder, name);
        if (other is not null && !ReferenceEquals(other, node))
        {
            return FileResult.AlreadyExists;
        }

        node.Name = name;
        return FileResult.Done;
    }

    public FileResult ReadFile(string path, int maxBytes, out byte[] bytes)
    {
        bytes = [];
        StoreNode? node = Find(path);
        if (node is null || node.IsFolder)
        {
            return FileResult.NotFound;
        }

        if (node.Bytes.Length > maxBytes)
        {
            return FileResult.TooLarge;
        }

        bytes = node.Bytes.AsSpan().ToArray();
        return FileResult.Done;
    }

    public FileResult WriteFile(string path, ReadOnlySpan<byte> bytes)
    {
        StoreNode? node = Find(path);
        if (node is not null && node.IsFolder)
        {
            return FileResult.AlreadyExists;
        }

        List<StoreNode>? folder = Find(FilePath.Parent(path))?.Children;
        if (folder is null)
        {
            return FileResult.NotFound;
        }

        string name = FilePath.Name(path);
        if (!IsFatName(name))
        {
            return FileResult.BadPath;
        }

        long used = _used - (node?.Bytes.Length ?? 0) + bytes.Length;
        if (used > MaxBytes)
        {
            return FileResult.Failed;
        }

        if (node is null)
        {
            node = new StoreNode(name, false);
            folder.Add(node);
        }

        node.Bytes = bytes.ToArray();
        _used = used;
        return FileResult.Done;
    }

    /// <summary>What has that path, null when nothing does.</summary>
    private StoreNode? Find(string path)
    {
        StoreNode? node = _root;
        string[] names = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < names.Length && node is not null; i++)
        {
            node = node.Children is null ? null : Child(node.Children, names[i]);
        }

        return node;
    }

    /// <summary>What a folder holds under that name, whatever its capitals.</summary>
    private static StoreNode? Child(List<StoreNode> folder, string name)
    {
        for (int i = 0; i < folder.Count; i++)
        {
            if (string.Equals(folder[i].Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return folder[i];
            }
        }

        return null;
    }

    /// <summary>What a file holds, or all the files under a folder, in bytes.</summary>
    private static long SizeOf(StoreNode node)
    {
        if (node.Children is null)
        {
            return node.Bytes.Length;
        }

        long size = 0;
        for (int i = 0; i < node.Children.Count; i++)
        {
            size += SizeOf(node.Children[i]);
        }

        return size;
    }

    private static FileEntry EntryOf(StoreNode node)
    {
        return new FileEntry(node.Name, node.IsFolder, (ulong)node.Bytes.Length);
    }

    /// <summary>
    /// Whether a FAT volume keeps a name as it is written: none of the characters FAT
    /// reserves, no space at either end and no dot at the end, which FAT drops.
    /// </summary>
    private static bool IsFatName(string name)
    {
        return name.Length > 0
            && name[0] != ' '
            && name[^1] != ' '
            && name[^1] != '.'
            && name.AsSpan().IndexOfAny(FatReservedCharacters) < 0;
    }
}
