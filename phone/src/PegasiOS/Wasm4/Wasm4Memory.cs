// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

namespace PegasiOS.Wasm4;

/// <summary>
/// Where things are in the console's memory: 64 KiB the console and the cartridge share. The
/// cartridge reads its buttons and writes its colors there, and draws on the framebuffer
/// either through the console's functions or byte by byte.
/// </summary>
internal static class Wasm4Memory
{
    /// <summary>The size of the memory in WebAssembly pages of 64 KiB.</summary>
    public const int Pages = 1;

    /// <summary>The four colors of the screen, 32 bits each, 0x00RRGGBB, little-endian.</summary>
    public const int Palette = 0x0004;

    /// <summary>The four draw colors, 4 bits each: 0 for transparent, 1 to 4 for a color of the palette.</summary>
    public const int DrawColors = 0x0014;

    /// <summary>The four gamepads, a byte of <see cref="Wasm4Buttons"/> each.</summary>
    public const int Gamepads = 0x0016;

    /// <summary>The pointer's column on the screen, 16 bits, signed: it may be off the screen.</summary>
    public const int MouseX = 0x001A;

    /// <summary>The pointer's row on the screen, 16 bits, signed.</summary>
    public const int MouseY = 0x001C;

    /// <summary>The pointer's buttons, bit 0 for the left one.</summary>
    public const int MouseButtons = 0x001E;

    /// <summary>What the cartridge asks of the console, <see cref="PreserveFramebuffer"/> among it.</summary>
    public const int SystemFlags = 0x001F;

    /// <summary>The screen: 160 rows of 160 pixels, 2 bits a pixel, the leftmost in the low bits.</summary>
    public const int Framebuffer = 0x00A0;

    /// <summary>The size of the framebuffer in bytes.</summary>
    public const int FramebufferLength = Wasm4Console.ScreenSize * Wasm4Console.ScreenSize / 4;

    /// <summary>The system flag that keeps the screen from being cleared before each frame.</summary>
    public const byte PreserveFramebuffer = 1;

    /// <summary>How many gamepads the console has.</summary>
    public const int GamepadCount = 4;
}
