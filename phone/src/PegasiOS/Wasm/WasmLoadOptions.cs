// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

namespace PegasiOS.Wasm;

/// <summary>
/// How a host has a module run, beyond what it gives the module to import
/// (<see cref="WasmImports"/>). By default a module takes its memory from the host, is called
/// by the host and never called back, and runs for as long as it wants.
/// </summary>
internal sealed class WasmLoadOptions
{
    /// <summary>The default, for a module the host gives a memory to.</summary>
    public static WasmLoadOptions Default { get; } = new();

    /// <summary>
    /// The name the module exports its own memory under, for a module that defines one. Null
    /// for a module the host gives a memory to, or that has none: a module that defines a
    /// memory is then not loaded, as nothing would limit it.
    /// </summary>
    public string? OwnMemory { get; init; }

    /// <summary>
    /// The most pages of 64 KiB the module's own memory may ever have, whatever the module
    /// declares. A module that starts with more is not loaded, and growing past it fails as
    /// it does when memory runs out.
    /// </summary>
    public int MaxMemoryPages { get; init; }

    /// <summary>
    /// True when the host's functions call the module while the module waits for them
    /// (<see cref="IWasmInstance.Call"/> from inside a <see cref="WasmHostFunction"/>): it is
    /// how a host has a module allocate the room for what it returns to it. One call back at
    /// a time: the module's code that runs then cannot have the host call back again.
    /// </summary>
    public bool CallsBack { get; init; }

    /// <summary>
    /// The most instructions one call of the host may run in the module, its calls back
    /// included; 0 for no limit. A call that runs past it stops, as on a trap.
    /// </summary>
    public long CallBudget { get; init; }
}
