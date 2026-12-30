// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;
using System.Collections.Generic;
using PegasiOS.Sdk;

namespace Files;

/// <summary>
/// The kinds of thing a folder holds, as Files tells them apart: a folder, and a file by what
/// its name ends with. A kind is its place here. It has a word, which a row says under the
/// name, and one of the system's pictures, on the row's left.
/// </summary>
internal static class EntryKinds
{
    public const int Folder = 0;

    /// <summary>A file whose name tells nothing of what it is.</summary>
    private const int File = 1;

    /// <summary>The first of the kinds a name's ending tells.</summary>
    private const int FirstByEnding = 2;

    private static readonly string[] s_names = ["Folder", "File", "Document", "Music", "Picture", "Text", "Video"];

    private static readonly RowIcon[] s_icons =
    [
        RowIcon.Folder, RowIcon.File, RowIcon.Document, RowIcon.Music, RowIcon.Picture, RowIcon.Text, RowIcon.Video
    ];

    /// <summary>The endings of the names of each kind an ending tells, in the order of those kinds.</summary>
    private static readonly string[][] s_endings =
    [
        ["pdf", "doc", "docx", "odt", "rtf", "xls", "xlsx", "ods", "ppt", "pptx", "odp", "epub"],
        ["mp3", "ogg", "oga", "opus", "wav", "flac", "m4a", "aac", "mid"],
        ["png", "jpg", "jpeg", "bmp", "gif", "webp", "svg", "tga", "ico"],
        ["txt", "md", "log", "ini", "cfg", "conf", "json", "xml", "csv", "yaml", "yml", "htm", "html"],
        ["mp4", "mkv", "avi", "mov", "webm", "m4v", "mpg", "mpeg"]
    ];

    /// <summary>The kind each ending tells, without regard to case: a folder of a thousand files asks a thousand times.</summary>
    private static readonly Dictionary<string, int> s_kinds = IndexEndings();

    /// <summary>The kind of a file, by its name.</summary>
    public static int OfFile(string name)
    {
        // A name that starts with its only dot has no ending: ".profile".
        int dot = name.LastIndexOf('.');
        if (dot <= 0 || dot == name.Length - 1)
        {
            return File;
        }

        return s_kinds.TryGetValue(name.Substring(dot + 1), out int kind) ? kind : File;
    }

    /// <summary>What a kind is called: "Folder", "Picture", or "File" for a name that tells nothing.</summary>
    public static string Name(int kind)
    {
        return s_names[kind];
    }

    /// <summary>The picture of the system that goes with a kind.</summary>
    public static RowIcon Icon(int kind)
    {
        return s_icons[kind];
    }

    private static Dictionary<string, int> IndexEndings()
    {
        Dictionary<string, int> kinds = new(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < s_endings.Length; i++)
        {
            foreach (string ending in s_endings[i])
            {
                kinds[ending] = FirstByEnding + i;
            }
        }

        return kinds;
    }
}
