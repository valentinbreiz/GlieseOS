// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;

namespace GlieseOS.Storage;

/// <summary>
/// A file the system keeps to itself in a folder of the volume's root: the "storage" interface
/// gives it to no app. An app has more than one way to name it, and each is seen here: the
/// volume does not tell capitals apart, and gives a file a second, short name of its own
/// ("WIFI~1.TXT").
/// </summary>
internal sealed class ReservedFile
{
    /// <summary>What the volume ends a short name with, before its number.</summary>
    private const char ShortMark = '~';

    private readonly string _folder;
    private readonly string _name;

    /// <param name="path">The file's path: a folder of the root, and a name in it.</param>
    public ReservedFile(string path)
    {
        _folder = FilePath.Name(FilePath.Parent(path));
        _name = FilePath.Name(path);
    }

    /// <summary>Whether a path may be the file's.</summary>
    /// <param name="path">A path <see cref="FilePath.IsValid"/> accepted.</param>
    public bool Is(string path)
    {
        return IsFolder(FilePath.Parent(path)) && Same(FilePath.Name(path), _name);
    }

    /// <summary>
    /// Whether giving what a path names another name would take the file out of its place, or
    /// put another there: it, or its folder, on either side.
    /// </summary>
    /// <param name="path">A path <see cref="FilePath.IsValid"/> accepted.</param>
    /// <param name="name">The new name.</param>
    public bool IsMovedBy(string path, string name)
    {
        string target = FilePath.Join(FilePath.Parent(path), name);
        return Is(path) || Is(target) || IsFolder(path) || IsFolder(target);
    }

    private bool IsFolder(string path)
    {
        return path != FilePath.Root && FilePath.Parent(path) == FilePath.Root && Same(FilePath.Name(path), _folder);
    }

    /// <summary>
    /// Whether a name may be the one kept. Which number a short name has is the volume's to
    /// say, and how much of the name comes before it: any that starts as the name does is taken for it.
    /// </summary>
    private static bool Same(string name, string kept)
    {
        ReadOnlySpan<char> typed = name.AsSpan().TrimEnd(". ");
        int mark = typed.IndexOf(ShortMark);
        return mark > 0
            ? kept.AsSpan().StartsWith(typed[..mark], StringComparison.OrdinalIgnoreCase)
            : typed.Equals(kept, StringComparison.OrdinalIgnoreCase);
    }
}
