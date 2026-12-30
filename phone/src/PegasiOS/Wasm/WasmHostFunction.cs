// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;

namespace PegasiOS.Wasm;

/// <summary>
/// A function the host gives a module. Its arguments are 32-bit integers, in the order the
/// module passes them: a number, or the address of something in the module's memory.
/// </summary>
/// <param name="memory">
/// The module's memory, empty when it has none the host reaches. Valid for the call only, and
/// no longer once the function called the module back: the module may have grown it.
/// </param>
/// <param name="arguments">The arguments of the call. Valid for the call only.</param>
/// <returns>The function's result, ignored when the import was declared without one.</returns>
/// <exception cref="WasmException">The call is refused: the module stops there, as on a trap.</exception>
internal delegate int WasmHostFunction(Span<byte> memory, ReadOnlySpan<int> arguments);
