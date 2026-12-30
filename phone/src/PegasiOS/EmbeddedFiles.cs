// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;
using System.IO;
using System.Text;
using PegasiOS.Wasm;

namespace PegasiOS;

/// <summary>
/// The files under Resources/, which PegasiOS.csproj embeds in the kernel. A file is named by
/// its path under that folder, with forward slashes ("Themes/Pegasi.skin.xml").
/// </summary>
internal static class EmbeddedFiles
{
    /// <summary>What PegasiOS.csproj puts before a file's path to name its resource.</summary>
    private const string Prefix = "PegasiOS/";

    /// <summary>How the files the build validates as WebAssembly modules are named.</summary>
    private const string ModuleExtension = ".wasm";

    /// <summary>Opens a file for reading.</summary>
    /// <exception cref="FileNotFoundException">No file of that path is embedded.</exception>
    public static Stream Open(string path)
    {
        string name = $"{Prefix}{path}";
        return typeof(EmbeddedFiles).Assembly.GetManifestResourceStream(name)
            ?? throw new FileNotFoundException($"Embedded file not found: {name}", name);
    }

    /// <summary>The bytes of a file.</summary>
    /// <exception cref="FileNotFoundException">No file of that path is embedded.</exception>
    public static byte[] ReadBytes(string path)
    {
        using Stream stream = Open(path);
        byte[] bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }

    /// <summary>
    /// A WebAssembly module. The build validates every file it embeds that is named *.wasm,
    /// with the kernel's engine (PegasiOS.csproj, ValidateWasmModules), and stops on one that
    /// is not valid: such a file is validated already, and the engine loads it without
    /// validating it again. A module under any other name was not checked by the build: the
    /// engine validates it when it loads it.
    /// </summary>
    /// <exception cref="FileNotFoundException">No file of that path is embedded.</exception>
    public static WasmModule ReadModule(string path)
    {
        return new WasmModule(ReadBytes(path), path.EndsWith(ModuleExtension, StringComparison.Ordinal));
    }

    /// <summary>
    /// The text of a file stored as UTF-8, without the byte order mark an editor may have put
    /// at its start.
    /// </summary>
    /// <exception cref="FileNotFoundException">No file of that path is embedded.</exception>
    public static string ReadText(string path)
    {
        ReadOnlySpan<byte> text = ReadBytes(path);
        ReadOnlySpan<byte> mark = Encoding.UTF8.Preamble;
        if (text.StartsWith(mark))
        {
            text = text[mark.Length..];
        }

        return Encoding.UTF8.GetString(text);
    }
}
