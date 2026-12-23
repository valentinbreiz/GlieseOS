using System;
using Aura.UI.Skin;
using Cosmos.Kernel.System.Diagnostics;
using Cosmos.Kernel.System.Graphics;

namespace GlieseOS.Ui;

/// <summary>
/// The pictures the watch's screens take from a skin: the icons of a list's rows, the glyphs
/// of the commands, the switch, the marks. The skin is PegasiOS's own, as that repository
/// has it (Resources/Themes/), read by the UI kit's ThemeManager, and painted in the watch's
/// accent as PegasiOS paints it. The shapes around them are drawn by <see cref="Paint"/>: the
/// skin's are sized for a phone.
/// </summary>
internal static class WatchSkin
{
    private const string Name = "Pegasi";

    /// <summary>The picture of how much of each pixel of the sheet is the accent, beside it in Themes/.</summary>
    private const string AccentFile = "PegasiAccent";

    /// <summary>The accent the sheet is drawn in and the color it lights up to, the first of PegasiOS's accents, as 0xRRGGBB.</summary>
    private const int DrawnAccent = 0x2F8FE8;
    private const int DrawnPressedAccent = 0x7CC4FF;

    private static ThemeManager? s_theme;

    /// <summary>Paints the sheet in another accent, once the skin took one.</summary>
    private static AccentPainter? s_painter;

    /// <summary>Reads the skin from the kernel's resources. A picture can be asked for once it has returned.</summary>
    public static void Load()
    {
        ThemeManager theme = new();
        theme.Load(
            WatchResources.ReadText($"Themes/{Name}.skin.xml"),
            contentPath => WatchResources.ReadBytes($"Themes/{contentPath}.bmp"));
        s_theme = theme;

        Log.WriteString("[GlieseOS] skin ");
        Log.WriteString(Name);
        Log.WriteString("\n");
    }

    /// <summary>A frame of the skin, by the name the skin's XML gives it ("list.icon.folder").</summary>
    public static Frame GetFrame(string name)
    {
        ThemeManager theme = s_theme ?? throw new InvalidOperationException("The watch's skin is not loaded.");
        return theme.GetFrame(name);
    }

    /// <summary>
    /// Paints the skin in an accent, each of its two colors 0xRRGGBB. The picture of the
    /// accent's shares is read the first time the skin takes another accent than the one it
    /// is drawn in. A picture shows the accent the next time it is drawn.
    /// </summary>
    /// <returns>False when the skin could not be painted: it keeps the accent it had.</returns>
    public static bool UseAccent(int rgb, int pressedRgb)
    {
        if (s_painter is null)
        {
            if (rgb == DrawnAccent && pressedRgb == DrawnPressedAccent)
            {
                return true;
            }

            try
            {
                // Every frame is a region of the one sheet.
                Frame.Region[] regions = GetFrame("button.normal").Regions;
                Image sheet = (regions.Length == 0 ? null : regions[0].Texture)
                    ?? throw new InvalidOperationException("the skin has no sheet.");
                s_painter = new AccentPainter(sheet, new Png(WatchResources.ReadBytes($"Themes/{AccentFile}.png")), DrawnAccent, DrawnPressedAccent);
            }
            catch (Exception ex)
            {
                Log.WriteString("[GlieseOS] accent failed: ");
                Log.WriteString(ex.Message);
                Log.WriteString("\n");
                return false;
            }
        }

        s_painter.Paint(rgb, pressedRgb);
        return true;
    }

    /// <summary>The width of a frame that is one picture.</summary>
    public static int WidthOf(Frame frame)
    {
        Aura.UI.Rectangle? source = SourceOf(frame);
        return source is null ? 0 : source.Width;
    }

    /// <summary>The height of a frame that is one picture.</summary>
    public static int HeightOf(Frame frame)
    {
        Aura.UI.Rectangle? source = SourceOf(frame);
        return source is null ? 0 : source.Height;
    }

    /// <summary>Where a frame's picture is on the sheet, null for a frame the skin left without one.</summary>
    private static Aura.UI.Rectangle? SourceOf(Frame frame)
    {
        return frame.Regions.Length == 0 ? null : frame.Regions[0].SourceRegion;
    }

    /// <summary>Draws a frame that is one picture, at its own size.</summary>
    /// <param name="opacity">255 as the skin has it, less for what cannot be used now.</param>
    public static void Draw(Canvas canvas, Frame? frame, int x, int y, byte opacity = 255)
    {
        if (frame is null || frame.Regions.Length == 0)
        {
            return;
        }

        Frame.Region region = frame.Regions[0];
        Aura.UI.Rectangle source = region.SourceRegion;
        if (region.Texture is null || source is null)
        {
            return;
        }

        canvas.DrawImage(
            region.Texture,
            new System.Drawing.Rectangle(x, y, source.Width, source.Height),
            new System.Drawing.Rectangle(source.Left, source.Top, source.Width, source.Height),
            opacity);
    }
}
