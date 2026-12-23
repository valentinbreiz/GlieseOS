using System.IO;
using System.Text;

namespace GlieseOS;

/// <summary>
/// The files embedded in the kernel: everything under Resources/, each by its path there
/// ("Themes/Pegasi.skin.xml").
/// </summary>
internal static class WatchResources
{
    /// <summary>What starts the name of every embedded file (GlieseOS.csproj).</summary>
    private const string Prefix = "GlieseOS/";

    /// <exception cref="FileNotFoundException">No file of that path is embedded.</exception>
    public static byte[] ReadBytes(string path)
    {
        using Stream stream = typeof(WatchResources).Assembly.GetManifestResourceStream($"{Prefix}{path}")
            ?? throw new FileNotFoundException($"Embedded file not found: {path}", path);
        using MemoryStream buffer = new();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    /// <summary>A file's text, read as UTF-8, without a byte order mark.</summary>
    public static string ReadText(string path)
    {
        byte[] bytes = ReadBytes(path);
        int start = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
        return Encoding.UTF8.GetString(bytes, start, bytes.Length - start);
    }
}
