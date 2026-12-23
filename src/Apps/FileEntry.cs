namespace GlieseOS.Apps;

/// <summary>A folder or a file of the sample storage <see cref="FilesSample"/> shows.</summary>
internal sealed class FileEntry
{
    public string Name { get; }

    /// <summary>The picture of its row, which says what it is.</summary>
    public RowIcon Icon { get; }

    /// <summary>What it is, in a word ("Folder", "Text").</summary>
    public string Kind { get; }

    /// <summary>A file's size in bytes, 0 for a folder.</summary>
    public int Size { get; }

    public bool IsFolder => Icon == RowIcon.Folder;

    /// <summary>A file's size as people write it ("1.2 KB"), nothing for a folder.</summary>
    public string Detail
    {
        get
        {
            if (IsFolder)
            {
                return string.Empty;
            }

            if (Size < 1024)
            {
                return $"{Size} B";
            }

            int unit = Size < 1024 * 1024 ? 1024 : 1024 * 1024;
            string name = unit == 1024 ? "KB" : "MB";
            int tenths = Size * 10 / unit;
            return tenths >= 100 ? $"{tenths / 10} {name}" : $"{tenths / 10}.{tenths % 10} {name}";
        }
    }

    public FileEntry(string name, RowIcon icon, string kind, int size)
    {
        Name = name;
        Icon = icon;
        Kind = kind;
        Size = size;
    }
}
