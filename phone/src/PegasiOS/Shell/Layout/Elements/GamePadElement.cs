// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using Aura.UI.Screens;
using PegasiOS.Apps;
using PegasiOS.Shell.Components;

namespace PegasiOS.Shell.Layout.Elements;

/// <summary>A GamePad of a layout: the buttons held on it.</summary>
internal sealed class GamePadElement : ScreenElement, IGamePad
{
    private readonly GamePad _pad;

    public PadButtons HeldButtons => _pad.Held;

    public GamePadElement(string id, GamePad pad) : base(id, "GamePad")
    {
        _pad = pad;
    }
}
