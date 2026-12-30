// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using Aura.UI;
using Aura.UI.Input;
using Aura.UI.Touch;

namespace GlieseOS.Shell.Phone.Components;

/// <summary>
/// A button of a gamepad: held for as long as the finger is on it, wherever the finger went
/// down, so a thumb can slide from one direction to the next. It has no tap.
/// </summary>
internal sealed class GamePadButton : Button
{
    /// <summary>Whether the finger is on the button now.</summary>
    public bool Held => PressedItem != NoItem;

    public GamePadButton(string text, int x, int y, int width, int height) : base(text, x, y, width, height)
    {
    }

    public override void Update()
    {
        PointerManager pointer = Gui.Pointer;
        PressedItem = pointer.IsLeftButtonDown && IsInside(pointer.X, pointer.Y) ? 0 : NoItem;
    }
}
