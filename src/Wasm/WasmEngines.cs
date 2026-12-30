// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

namespace GlieseOS.Wasm;

/// <summary>
/// The engine GlieseOS runs its modules in. The kernel's screens take it from here, and so
/// does the validator of the build (src/GlieseOS.WasmValidator): a module of the image is
/// validated when the image is built and not again when it is loaded, which is right only
/// while the engine that validated it is the one that runs it.
/// </summary>
internal static class WasmEngines
{
    /// <summary>A new engine: WACS.</summary>
    public static IWasmEngine Create()
    {
        return new WacsEngine();
    }
}
