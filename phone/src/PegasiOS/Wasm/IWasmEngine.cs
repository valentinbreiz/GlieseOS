// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;

namespace PegasiOS.Wasm;

/// <summary>
/// What runs WebAssembly modules in the kernel. The shell and the hosts built on it (the WASM-4
/// console, the apps) name this interface only, so the engine under it can change: WACS today,
/// an interpreter of Cosmos's own when there is one.
/// </summary>
internal interface IWasmEngine
{
    /// <summary>The engine's name, for the log and the screen.</summary>
    string Name { get; }

    /// <summary>
    /// Decodes a module and validates it, without linking it or running any of its code. It is
    /// the check <see cref="Instantiate"/> makes of a module that was not validated, on its
    /// own: the build runs it on the modules of the kernel's image.
    /// </summary>
    /// <param name="module">The bytes of the .wasm file.</param>
    /// <param name="progress">
    /// Called as the validation goes: with how much of the module's code is validated, then
    /// how much there is, in a measure of the engine's own. Null when nothing shows it.
    /// </param>
    /// <exception cref="WasmException">The module is not valid.</exception>
    void Validate(byte[] module, Action<int, int>? progress = null);

    /// <summary>
    /// Decodes a module, validates it unless that was done already, links it to the host's
    /// imports and runs its start function, if it has one. Whether it was validated or not, a
    /// module is linked each time: an import the host does not give stops it here.
    /// </summary>
    /// <param name="module">The .wasm file, and whether it was validated already.</param>
    /// <param name="options">How the module is run: its own memory and the limit to it, calls back, a budget.</param>
    /// <param name="imports">
    /// Everything the module is allowed to reach outside itself, one entry for each module name
    /// it imports from. At most one of them gives a memory.
    /// </param>
    /// <exception cref="WasmException">
    /// The module is not valid, asks for an import the host does not give, has a memory the
    /// options do not allow, or trapped in its start function.
    /// </exception>
    IWasmInstance Instantiate(WasmModule module, WasmLoadOptions options, params WasmImports[] imports);
}
