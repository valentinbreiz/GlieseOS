// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;
using Aura.UI.Drawing;
using Cosmos.Kernel.System.Diagnostics;
using Cosmos.Kernel.System.Graphics.Fonts;

namespace GlieseOS.Shell.Phone;

/// <summary>
/// The font of the phone's text: Open Sans, drawn with soft edges, at the size and in the lines
/// of the bitmap font the shell was laid out with, so that every screen keeps its layout.
/// <para>
/// The font is embedded in the kernel with its license, the SIL Open Font License 1.1
/// (Resources/Fonts/OFL.txt), which asks for the two to go together.
/// </para>
/// </summary>
internal static class ShellFont
{
    /// <summary>The font's path among the files embedded in the kernel.</summary>
    private const string FileName = "Fonts/OpenSans-Regular.ttf";

    /// <summary>The size the glyphs are drawn at: a capital is 20 pixels high, as in the bitmap font.</summary>
    private const int SizePx = 38;

    /// <summary>The height of a line: the cell of Cosmos's default font, 16 by 32 pixels.</summary>
    private const int LineHeight = 32;

    /// <summary>How far below the top of a line the baseline is, where the default font has it.</summary>
    private const int Baseline = 26;

    /// <summary>Reads the font from the kernel's resources.</summary>
    /// <returns>
    /// The font, or Cosmos's default bitmap font when it cannot be read: the screens are laid
    /// out the same with either.
    /// </returns>
    public static Font Load()
    {
        try
        {
            TrueTypeFont font = new(EmbeddedFiles.ReadBytes(FileName));
            OutlineFont outline = new(font, SizePx, LineHeight, Baseline);
            Log.WriteString("[GlieseOS] font Open Sans ");
            Log.WriteNumber(SizePx);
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
