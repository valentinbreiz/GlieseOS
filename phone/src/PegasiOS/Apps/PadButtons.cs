// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;

namespace PegasiOS.Apps;

/// <summary>
/// The buttons of a GamePad, as an app's code reads them: the bits of the "pad-buttons" flags
/// of apps/sdk/wit/pegasi.wit, in that order.
/// </summary>
[Flags]
internal enum PadButtons
{
    None = 0,
    Left = 1,
    Right = 2,
    Up = 4,
    Down = 8,

    /// <summary>The first action button, A unless the layout names it: X or the space bar on a keyboard.</summary>
    A = 16,

    /// <summary>The second action button, B unless the layout names it: Z or C on a keyboard.</summary>
    B = 32
}
