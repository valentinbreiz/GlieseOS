// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using Aura.UI;
using Aura.UI.Input;
using Aura.UI.Screens;
using GlieseOS.Apps;
using GlieseOS.Shell.Phone.Components;
using GlieseOS.Wasm4;

namespace GlieseOS.Shell.Phone.Layout.Elements;

/// <summary>
/// A Wasm4 of a layout: a WASM-4 console with a cartridge of the app's package in it, and its
/// screen. The console is the system's, and it runs when the app's code says so.
/// </summary>
internal sealed class Wasm4Element : ScreenElement, ICartridgeScreen
{
    private readonly Wasm4View _view;
    private readonly Wasm4Console _console;

    public Wasm4Element(string id, Wasm4View view, Wasm4Console console) : base(id, "Wasm4")
    {
        _view = view;
        _console = console;
    }

    public string? RunFrames(int frames, Wasm4Buttons buttons)
    {
        // A finger on the console's screen is its pointer.
        PointerManager pointer = Gui.Pointer;
        bool pressed = pointer.IsLeftButtonDown && _view.IsInside(pointer.X, pointer.Y);
        _console.SetPointer(_view.ColumnAt(pointer.X), _view.RowAt(pointer.Y), pressed);
        _console.SetGamepad(0, buttons);

        for (int frame = 0; frame < frames; frame++)
        {
            _console.RunFrame();
        }

        // A cartridge that stopped keeps its last screen, which is shown before the app stops.
        _view.Show(_console);
        return _console.Fault;
    }
}
