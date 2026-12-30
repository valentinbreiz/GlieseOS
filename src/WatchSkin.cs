using System.Drawing;
using Aura.UI;
using Aura.UI.Skin;
using Aura.UI.Touch;
using Cosmos.Kernel.System.Diagnostics;
using Cosmos.Kernel.System.Graphics;

namespace GlieseOS;

/// <summary>
/// The skin of the watch's screens, for the touch components of the UI kit. The pictures (the
/// icons of a list's rows, the glyphs of the commands, the switch, the marks) are those of
/// PegasiOS's skin, as that repository has it (Resources/Themes/). The kit draws the shapes
/// around them for a round panel (<see cref="TouchStyle.ForWatch"/>), in the skin's colors on
/// the black an OLED panel leaves unlit.
/// </summary>
internal static class WatchSkin
{
    private const string Name = "Pegasi";

    /// <summary>The picture of how much of each pixel of the sheet is the accent, beside it in Themes/.</summary>
    private const string AccentFile = "PegasiAccent";

    private static readonly TouchPalette s_palette = new()
    {
        Text = Color.White,
        DimText = Color.FromArgb(0xFF, 0x9F, 0xB0, 0xC8),
        OffText = Color.FromArgb(0xFF, 0x4A, 0x56, 0x6E),
        Background = Color.Black,
        Surface = Color.FromArgb(0xFF, 0x16, 0x21, 0x3A),
        SurfacePressed = Color.FromArgb(0xFF, 0x26, 0x38, 0x5E)
    };

    /// <summary>Reads the skin from the kernel's resources and gives it to the kit, whose touch components can be created once it has returned.</summary>
    public static void Load()
    {
        ThemeManager theme = new();
        theme.Load(
            WatchResources.ReadText($"Themes/{Name}.skin.xml"),
            contentPath => WatchResources.ReadBytes($"Themes/{contentPath}.bmp"));

        TouchStyle style = TouchStyle.ForWatch(Gui.Font, "No text. The watch has no keyboard to write one with.");
        TouchSkin.Use(theme, s_palette, style, static () => new Png(WatchResources.ReadBytes($"Themes/{AccentFile}.png")));

        Log.WriteString("[GlieseOS] skin ");
        Log.WriteString(Name);
        Log.WriteString("\n");
    }
}
