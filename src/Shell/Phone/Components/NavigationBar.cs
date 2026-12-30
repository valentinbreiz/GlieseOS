// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;
using Aura.UI.Components;
using Aura.UI.Touch;

namespace GlieseOS.Shell.Phone.Components;

/// <summary>
/// The bar at the bottom of the screen: Back on the left, Home in the middle. Each takes a
/// third of the bar, so the finger does not have to aim.
/// </summary>
internal sealed class NavigationBar : Container
{
    public const int BarHeight = 72;

    private readonly IconButton _back;
    private readonly IconButton _home;

    /// <summary>Called on a tap on Back.</summary>
    public Action? Back
    {
        get => _back.Click;
        set => _back.Click = value;
    }

    /// <summary>Called on a tap on Home.</summary>
    public Action? Home
    {
        get => _home.Click;
        set => _home.Click = value;
    }

    /// <summary>Back is dimmed while there is no screen to go back to.</summary>
    public bool CanGoBack
    {
        get => _back.IsEnabled;
        set => _back.IsEnabled = value;
    }

    public NavigationBar(int y, int width) : base(0, y, width, BarHeight, Theme.GetFrame("window.bar"))
    {
        int third = width / 3;
        _back = NewButton("back", 0, third);
        _home = NewButton("home", third, width - (third * 2));
        AddChild(_back);
        AddChild(_home);
    }

    /// <summary>A button of the bar, which shows the glyph of that name in the skin.</summary>
    private static IconButton NewButton(string glyph, int x, int width)
    {
        return new IconButton(
            Theme.GetFrame($"button.navigation.{glyph}"),
            Theme.GetFrame($"button.navigation.{glyph}.disabled"),
            "button.navigation.pressed",
            x,
            0,
            width,
            BarHeight);
    }
}
