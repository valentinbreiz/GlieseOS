// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

namespace GlieseOS.Storage;

/// <summary>
/// A path of the device's storage, as an app writes it: from the volume's root, "/", with one
/// "/" between two names ("/Documents/Notes"). An app names a place by such a path and by
/// nothing else, so it reaches nothing outside the volume: there is no name for the folder
/// above the root, and none for another volume.
/// </summary>
internal static class FilePath
{
    /// <summary>The volume's root.</summary>
    public const string Root = "/";

    /// <summary>The longest name a folder or a file has, in characters.</summary>
    public const int MaxNameLength = 255;

    private const char Separator = '/';

    /// <summary>The first character that is not a control character.</summary>
    private const char FirstPrintable = ' ';

    private const char Delete = '\x7F';

    /// <summary>
    /// Whether a text is a path of the volume: the root, or names from the root with one "/"
    /// before each. A name is not empty, is not made of dots alone ("." and ".." are no
    /// names), is no longer than <see cref="MaxNameLength"/> and holds no "\" and no control
    /// character.
    /// </summary>
    public static bool IsValid(string path)
    {
        if (path.Length == 0 || path[0] != Separator)
        {
            return false;
        }

        if (path.Length == 1)
        {
            return true;
        }

        int start = 1;
        while (start <= path.Length)
        {
            int end = path.IndexOf(Separator, start);
            if (end < 0)
            {
                end = path.Length;
            }

            if (!IsName(path, start, end - start))
            {
                return false;
            }

            start = end + 1;
        }

        return true;
    }

    /// <summary>
    /// Whether a text is a name a path can end with: not empty, not made of dots alone, no
    /// longer than <see cref="MaxNameLength"/>, and with no "/", no "\" and no control
    /// character in it.
    /// </summary>
    public static bool IsName(string name)
    {
        return name.IndexOf(Separator) < 0 && IsName(name, 0, name.Length);
    }

    /// <summary>The path of what has that name in a folder.</summary>
    /// <param name="folder">A path <see cref="IsValid"/> accepted.</param>
    public static string Join(string folder, string name)
    {
        return folder == Root ? $"{Root}{name}" : $"{folder}{Separator}{name}";
    }

    /// <summary>The path of the folder a path is in. The root is in itself.</summary>
    /// <param name="path">A path <see cref="IsValid"/> accepted.</param>
    public static string Parent(string path)
    {
        int last = path.LastIndexOf(Separator);
        return last <= 0 ? Root : path.Substring(0, last);
    }

    /// <summary>The name a path ends with. The root has none: an empty text.</summary>
    /// <param name="path">A path <see cref="IsValid"/> accepted.</param>
    public static string Name(string path)
    {
        return path.Substring(path.LastIndexOf(Separator) + 1);
    }

    private static bool IsName(string path, int start, int length)
    {
        if (length == 0 || length > MaxNameLength)
        {
            return false;
        }

        bool dots = true;
        for (int i = start; i < start + length; i++)
        {
            char character = path[i];
            if (character < FirstPrintable || character == Delete || character == '\\')
            {
                return false;
            }

            dots &= character == '.';
        }

        // "." and "..": the folder itself and the one above it, which a path does not name.
        // No volume keeps a name of dots alone either.
        return !dots;
    }
}
