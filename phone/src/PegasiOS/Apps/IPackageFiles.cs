// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System.IO;
using PegasiOS.Wasm;

namespace PegasiOS.Apps;

/// <summary>
/// The files of a package, wherever the package is: in the kernel's image, or in a file of the
/// phone's storage. An <see cref="AppPackage"/> reads its manifest, its layout and its code
/// through it.
/// </summary>
internal interface IPackageFiles
{
    /// <summary>The bytes of a file of the package.</summary>
    /// <exception cref="FileNotFoundException">The package holds no file of that name.</exception>
    byte[] ReadBytes(string file);

    /// <summary>
    /// A WebAssembly module of the package: the app's code, or a cartridge. It says whether
    /// its bytes were validated already (<see cref="WasmModule.Validated"/>).
    /// </summary>
    /// <exception cref="FileNotFoundException">The package holds no file of that name.</exception>
    /// <exception cref="WasmException">The module is not valid.</exception>
    WasmModule ReadModule(string file);

    /// <summary>
    /// Whether <see cref="ReadModule"/> gives that module without validating it first: a
    /// screen that is about to wait for a validation says so.
    /// </summary>
    bool IsValidated(string file);
}
