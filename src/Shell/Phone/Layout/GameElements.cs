// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;
using System.IO;
using Aura.UI.Layout;
using Aura.UI.Screens;
using GlieseOS.Shell.Phone.Components;
using GlieseOS.Shell.Phone.Layout.Elements;
using GlieseOS.Wasm;
using GlieseOS.Wasm4;

namespace GlieseOS.Shell.Phone.Layout;

/// <summary>
/// The elements a layout file of the phone has and the UI kit does not: those of its games. The
/// kit reads the file (<see cref="ScreenLayout.Parse"/>), and asks here for what it does not know.
/// <list type="bullet">
/// <item>Wasm4, the screen of a WASM-4 console: id, cartridge (the file of the app's package the
/// console runs), scale (how many pixels a pixel of the console takes each way, by default as many
/// as the screen has room for). The package has to use the "wasm4" interface.</item>
/// <item>GamePad, four directions and two action buttons the app reads: id, a and b (what the two
/// action buttons say, "A" and "B" by default).</item>
/// </list>
/// </summary>
internal sealed class GameElements
{
    private readonly Func<string, Wasm4Console> _loadCartridge;

    /// <param name="loadCartridge">
    /// Gives a console with the cartridge of that name in it. It throws when the app's package has
    /// no such cartridge, or may not run one.
    /// </param>
    public GameElements(Func<string, Wasm4Console> loadCartridge)
    {
        _loadCartridge = loadCartridge;
    }

    /// <summary>Builds an element into the layout, and gives the node that places it.</summary>
    /// <returns>Null for an element the phone does not know either.</returns>
    /// <exception cref="InvalidDataException">The element is wrong, or names a cartridge that could not be loaded.</exception>
    public ComponentNode? Build(LayoutTag element, ScreenLayout layout)
    {
        return element.Name switch
        {
            "Wasm4" => BuildWasm4(element, layout),
            "GamePad" => BuildGamePad(element, layout),
            _ => null
        };
    }

    private ComponentNode BuildWasm4(LayoutTag element, ScreenLayout layout)
    {
        element.Allow("id", "cartridge", "scale");
        string cartridge = element.Text("cartridge") ?? throw element.Error("<Wasm4> has no cartridge.");
        int largest = layout.ContentWidth / Wasm4Console.ScreenSize;
        int scale = element.Number("scale", largest);
        if (scale < 1 || scale > largest)
        {
            throw element.Error($"scale=\"{scale}\": a <Wasm4> has a scale of 1 to {largest} on this screen.");
        }

        // The cartridge first: one that is not loaded leaves no component behind.
        Wasm4Console console = LoadCartridge(element, cartridge);
        Wasm4View view = new(0, 0, scale);
        ComponentNode node = layout.Add(view, Alignment.Center);
        if (element.Id is string id)
        {
            layout.Register(new Wasm4Element(id, view, console));
        }

        return node;
    }

    private static ComponentNode BuildGamePad(LayoutTag element, ScreenLayout layout)
    {
        element.Allow("id", "a", "b");
        GamePad pad = new(layout.ContentWidth, ActionName(element, "a", "A"), ActionName(element, "b", "B"));
        ComponentNode node = layout.Add(pad, Alignment.Stretch);
        if (element.Id is string id)
        {
            layout.Register(new GamePadElement(id, pad));
        }

        return node;
    }

    private Wasm4Console LoadCartridge(LayoutTag element, string cartridge)
    {
        try
        {
            return _loadCartridge(cartridge);
        }
        catch (Exception ex) when (ex is WasmException or IOException or InvalidDataException)
        {
            // No such file in the package, a package that may not run a cartridge, or a module
            // the console cannot run.
            throw element.Error($"the cartridge '{cartridge}' was not loaded: {ex.Message}");
        }
    }

    /// <summary>What an action button of a GamePad says: a few characters, which fit on it.</summary>
    private static string ActionName(LayoutTag element, string name, string byDefault)
    {
        string text = element.Text(name) ?? byDefault;
        if (text.Length < 1 || text.Length > GamePad.MaxActionNameLength)
        {
            throw element.Error($"{name}=\"{text}\": an action button's name has 1 to {GamePad.MaxActionNameLength} characters.");
        }

        return text;
    }
}
