// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

namespace PegasiOS.Wasm;

/// <summary>
/// The bytes of a .wasm file, and whether they were validated already. Validating a module is
/// what makes it safe to run: it proves, before any of its code runs, that the code stays on
/// its own stack, in its own locals and within the functions, memories and tables the module
/// declares. It is also most of the time a module takes to load, so the kernel validates a
/// file once, not each time it loads it.
/// </summary>
internal sealed class WasmModule
{
    /// <summary>The bytes of the .wasm file.</summary>
    public byte[] Bytes { get; }

    /// <summary>
    /// True when the kernel's engine (<see cref="WasmEngines"/>) validated these very bytes
    /// already: it then loads them without validating them again. That is true of a file of
    /// the kernel's image, which the build validates (EmbeddedFiles.ReadModule), and of the
    /// bytes the kernel validated itself since it started and kept: a module of an installed
    /// package (ArchivePackageFiles.ReadModule). False for bytes from anywhere else: the
    /// engine validates them when it loads them.
    /// </summary>
    public bool Validated { get; }

    /// <param name="bytes">The bytes of the .wasm file.</param>
    /// <param name="validated">Whether the kernel's engine validated these bytes already.</param>
    public WasmModule(byte[] bytes, bool validated)
    {
        Bytes = bytes;
        Validated = validated;
    }
}
