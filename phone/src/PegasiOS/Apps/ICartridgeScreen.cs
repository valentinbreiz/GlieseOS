// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using PegasiOS.Wasm4;

namespace PegasiOS.Apps;

/// <summary>An element of an app's layout that runs a WASM-4 cartridge of the app's package and shows its screen.</summary>
internal interface ICartridgeScreen
{
    /// <summary>
    /// Runs frames of the cartridge with those buttons of the gamepad held, one after the other,
    /// and shows the last one. A call with no frame runs nothing.
    /// </summary>
    /// <returns>Why the cartridge stopped, null for one that goes on.</returns>
    string? RunFrames(int frames, Wasm4Buttons buttons);
}
