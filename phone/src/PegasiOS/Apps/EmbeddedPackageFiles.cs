// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using PegasiOS.Wasm;

namespace PegasiOS.Apps;

/// <summary>
/// The files of a package of the kernel's image: a folder under Resources/. The build
/// validated its modules (<see cref="EmbeddedFiles.ReadModule"/>).
/// </summary>
internal sealed class EmbeddedPackageFiles : IPackageFiles
{
    private readonly string _folder;

    /// <param name="folder">The package's folder under Resources/ ("Apps/About").</param>
    public EmbeddedPackageFiles(string folder)
    {
        _folder = folder;
    }

    public byte[] ReadBytes(string file)
    {
        return EmbeddedFiles.ReadBytes($"{_folder}/{file}");
    }

    public WasmModule ReadModule(string file)
    {
        return EmbeddedFiles.ReadModule($"{_folder}/{file}");
    }

    /// <summary>A module of the image is loaded as it is, or validated by the engine as it loads it: nothing waits here.</summary>
    public bool IsValidated(string file)
    {
        return true;
    }
}
