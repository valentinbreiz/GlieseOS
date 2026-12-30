// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;
using Aura.UI.Touch.Layout;
using PegasiOS.Apps.Abi;
using PegasiOS.Wasm;
using PegasiOS.Wasm4;

namespace PegasiOS.Apps.Interfaces;

/// <summary>
/// The "wasm4" interface: the WASM-4 consoles of the app's layout, its Wasm4 elements. Each
/// runs a cartridge of the app's package, a WebAssembly module of its own which the system
/// runs beside the app's. The app says when a console runs and which buttons are held; it
/// reaches nothing of the cartridge, and the cartridge nothing but its console.
/// <para>
/// A cartridge's memory is the console's 64 KiB. It has no budget: it runs in the engine's
/// fastest interpreter, which counts nothing, so one that never returns from a frame holds
/// the phone.
/// </para>
/// </summary>
internal static class Wasm4Interface
{
    public const string Name = "wasm4";

    /// <summary>The most frames one call runs: a tenth of a second of the game.</summary>
    public const int MaxFramesPerRun = Wasm4Console.FramesPerSecond / 10;

    /// <summary>The bits of the "wasm4-buttons" flags of apps/sdk/wit/pegasi.wit, in that order.</summary>
    private const int ActionBits = 0x03;
    private const int DirectionBits = 0x3C;

    /// <summary>The imports of the interface, for one app.</summary>
    /// <param name="element">
    /// The element the app has that number for, from the function the app called: it throws a
    /// <see cref="WasmException"/> for a number the app was never given.
    /// </param>
    public static WasmImports Create(Func<int, string, LayoutElement> element)
    {
        WasmImports imports = new(AppAbi.Interface(Name));

        // run(element, frames, buttons)
        imports.AddAction("run", 3, (memory, arguments) => Run(element(arguments[0], "wasm4.run"), arguments[1], arguments[2]));
        return imports;
    }

    private static int Run(LayoutElement element, int frames, int buttons)
    {
        // As the app's code counts them: a count below none is its mistake, not four billion frames.
        if (frames < 0 || frames > MaxFramesPerRun)
        {
            throw new WasmException($"wasm4.run: {frames} frames, and one call runs {MaxFramesPerRun} at most.");
        }

        if ((buttons & ~(ActionBits | DirectionBits)) != 0)
        {
            throw new WasmException($"wasm4.run: the buttons {(uint)buttons} are not all a gamepad's.");
        }

        // The flags have the six buttons one after the other, and the console's byte has its
        // four directions in its high bits.
        Wasm4Buttons held = (Wasm4Buttons)((buttons & ActionBits) | ((buttons & DirectionBits) << 2));
        if (element is not ICartridgeScreen screen)
        {
            throw new WasmException($"wasm4.run: {element.Kind} '{element.Id}' has no cartridge.");
        }

        return screen.RunFrames(frames, held) is string fault
            ? throw new WasmException($"wasm4.run: the cartridge stopped: {fault}")
            : 0;
    }
}
