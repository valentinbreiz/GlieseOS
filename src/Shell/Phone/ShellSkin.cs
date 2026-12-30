// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;
using System.Drawing;
using Aura.UI;
using Aura.UI.Skins;
using Aura.UI.Touch;
using Cosmos.Kernel.System.Diagnostics;
using Cosmos.Kernel.System.Graphics;

namespace GlieseOS.Shell.Phone;

/// <summary>
/// The skin of the shell: the frames the phone's components are drawn with. A frame is a
/// picture, or several that stretch around a middle, cut from one sheet. The sheet and the XML
/// that names the frames are embedded in the kernel, in the skin format of the UI kit, which
/// reads them; scripts/make-skin.py draws both. The skin has the frames the
/// kit's touch components ask for (<see cref="Theme"/>) and those of the shell's own
/// components, and nothing else. The kit keeps its own skin for the desktop's components.
/// </summary>
internal static class ShellSkin
{
    /// <summary>The skin's name: its XML is Themes/Pegasi.skin.xml, which names its sheet.</summary>
    private const string Name = "Pegasi";

    /// <summary>The picture of how much of each pixel of the sheet is the accent, beside it in Themes/.</summary>
    private const string AccentFile = "PegasiAccent";

    private static readonly ThemeColors s_colors = new()
    {
        Text = Color.White,
        DimText = Color.FromArgb(0xFF, 0x9F, 0xB0, 0xC8),
        OffText = Color.FromArgb(0xFF, 0x4A, 0x56, 0x6E)
    };

    /// <summary>
    /// Reads the skin and gives it to the kit's touch components, with the colors of the phone's
    /// text. A component can be created once it has returned.
    /// </summary>
    public static void Load()
    {
        Skin skin = new(
            EmbeddedFiles.ReadText($"Themes/{Name}.skin.xml"),
            contentPath => EmbeddedFiles.ReadBytes($"Themes/{contentPath}.bmp"));
        Theme.Use(skin, s_colors, Style.ForPhone(Gui.Font), static () => new Png(EmbeddedFiles.ReadBytes($"Themes/{AccentFile}.png")));

        Log.WriteString("[GlieseOS] skin ");
        Log.WriteString(Name);
        Log.WriteString("\n");
    }

    /// <summary>Paints the skin in an accent. One that could not be painted keeps the accent it had, and the log says why.</summary>
    public static void UseAccent(Accent accent)
    {
        try
        {
            Theme.UseAccent(accent);
        }
        catch (Exception ex)
        {
            Log.WriteString("[GlieseOS] accent failed: ");
            Log.WriteString(ex.Message);
            Log.WriteString("\n");
        }
    }
}
