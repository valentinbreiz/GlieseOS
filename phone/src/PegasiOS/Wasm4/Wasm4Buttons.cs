// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;

namespace PegasiOS.Wasm4;

/// <summary>The buttons of a gamepad, as the bits of its byte in the console's memory.</summary>
[Flags]
internal enum Wasm4Buttons : byte
{
    None = 0,

    /// <summary>The first action button, X on a keyboard.</summary>
    X = 1,

    /// <summary>The second action button, Z on a keyboard.</summary>
    Z = 2,

    Left = 16,
    Right = 32,
    Up = 64,
    Down = 128
}
