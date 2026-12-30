using System;
using System.IO;
using Aura.UI.Drawing;
using Cosmos.Kernel.System.Diagnostics;
using Cosmos.Kernel.System.Graphics.Fonts;

namespace GlieseOS.Shell.Watch;

/// <summary>
/// The font of the watch's text: Open Sans, which the UI kit draws with soft edges.
/// <para>
/// The font is embedded in the kernel with its license, the SIL Open Font License 1.1
/// (Resources/Fonts/OFL.txt), which asks for the two to go together.
/// </para>
/// </summary>
internal static class WatchFont
{
    /// <summary>The font's name among the files embedded in the kernel.</summary>
    private const string ResourceName = "GlieseOS/Fonts/OpenSans-Regular.ttf";

    /// <summary>Reads the font from the kernel's resources, for lines of text of that height.</summary>
    /// <returns>The font, or Cosmos's default bitmap font when it cannot be read.</returns>
    public static Font Load(int lineHeight)
    {
        try
        {
            using Stream stream = typeof(WatchFont).Assembly.GetManifestResourceStream(ResourceName)
                ?? throw new FileNotFoundException($"Embedded file not found: {ResourceName}", ResourceName);
            TrueTypeFont font = new(stream);

            // The proportions GlieseOS draws the same font in: glyphs of 38 pixels in lines of
            // 32, with the baseline 26 pixels down.
            OutlineFont outline = new(font, lineHeight * 19 / 16, lineHeight, lineHeight * 13 / 16);
            Log.WriteString("[GlieseOS] font Open Sans, lines of ");
            Log.WriteNumber(lineHeight);
            Log.WriteString(" px\n");
            return outline;
        }
        catch (Exception ex)
        {
            Log.WriteString("[GlieseOS] font failed: ");
            Log.WriteString(ex.Message);
            Log.WriteString("\n");
            return PCScreenFont.DefaultFont;
        }
    }
}
