// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;

namespace PegasiOS.Wasm;

/// <summary>
/// Fills the memory a host gives a module before the module sees it: the engine calls it once
/// the memory is allocated, zeroed, and before the module's data is copied into it or any of
/// its code runs.
/// </summary>
internal delegate void WasmMemoryPreparer(Span<byte> memory);
