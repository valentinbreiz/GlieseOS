// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;

namespace PegasiOS.Wasm;

/// <summary>A module loaded by an <see cref="IWasmEngine"/>, ready to be called.</summary>
internal interface IWasmInstance
{
    /// <summary>
    /// The module's memory, which the host reads and writes too: the one the host gave it, or
    /// its own (<see cref="WasmLoadOptions.OwnMemory"/>). Ask again on each use: it is not to
    /// be kept across a call into the module, which may grow it.
    /// </summary>
    /// <exception cref="InvalidOperationException">The module has no memory the host reaches.</exception>
    Span<byte> Memory { get; }

    /// <summary>Whether the module exports a function of that name.</summary>
    bool Exports(string function);

    /// <summary>
    /// Calls an exported function that takes 32-bit integers and returns one, or nothing. From
    /// inside a function of the host, it is a call back: the module must have been loaded for
    /// them (<see cref="WasmLoadOptions.CallsBack"/>).
    /// </summary>
    /// <returns>What the function returned, 0 when it returns nothing.</returns>
    /// <exception cref="WasmException">
    /// The function is not exported, the module trapped or ran past its budget, or the call is
    /// a call back the module was not loaded for.
    /// </exception>
    int Call(string function, params ReadOnlySpan<int> arguments);
}
