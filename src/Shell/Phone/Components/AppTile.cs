// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using Aura.UI;
using Aura.UI.Drawing;
using Aura.UI.Touch;

namespace GlieseOS.Shell.Phone.Components;

/// <summary>
/// An entry of the home screen: an icon, which is a frame of the shell's skin with the first
/// letter of the name over it, and the name under it. A tap opens what it stands for.
/// </summary>
internal sealed class AppTile : Button
{
    public const int TileWidth = 176;
    public const int TileHeight = 196;

    private const int IconSize = 128;
    private const int LetterScale = 2;
    private const int CaptionGap = 12;

    /// <summary>The first letter of the name, drawn on the icon.</summary>
    private readonly string _letter;

    /// <param name="iconFrame">The frame of the skin the icon is drawn with while the tile is at rest.</param>
    public AppTile(string name, string iconFrame)
        : base(name, 0, 0, TileWidth, TileHeight, iconFrame, "button.tile.pressed")
    {
        _letter = name.Substring(0, 1);
    }

    public override void Paint(Painter painter, int top)
    {
        // The tile's frame is its icon's: it covers the icon and not the name under it.
        int iconX = (Width - IconSize) / 2;
        painter.DrawFrame(OwnFrame, iconX, top, IconSize, IconSize);

        // The letter twice the font's size, in the middle of the icon.
        int letterWidth = TextDrawing.MeasureString(Gui.Font, _letter, LetterScale);
        int letterHeight = Gui.Font.Height * LetterScale;
        TextDrawing.DrawString(painter.Canvas, _letter, Gui.Font, Theme.Colors.Text, iconX + ((IconSize - letterWidth) / 2), top + ((IconSize - letterHeight) / 2), LetterScale);

        painter.DrawText(Text, Gui.Font, Theme.Colors.Text, (Width - Gui.Font.MeasureString(Text)) / 2, top + IconSize + CaptionGap);
    }
}
