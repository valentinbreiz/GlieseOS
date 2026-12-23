using System;
using Cosmos.Kernel.System.Graphics;

namespace GlieseOS.Ui;

/// <summary>
/// Paints the skin's sheet in another accent, as PegasiOS does (its Shell/AccentPainter.cs,
/// which this is, with an accent given as its two colors). The sheet is drawn in one accent,
/// and beside it is a picture of the same size that says how much of each pixel is that accent
/// (its red, 0 to 255) and its pressed color (its green). A pixel's color is a blend of the
/// shapes laid on it, so taking the accent out and the new one in is, on each channel,
/// c + share × (new − old) / 255. A pixel no accent is part of is never touched.
/// <para>
/// Every frame of the skin is a region of that one sheet, which is read each time a frame is
/// drawn: once the sheet is painted, a picture shows the new accent the next time it is drawn.
/// </para>
/// </summary>
internal sealed class AccentPainter
{
    private readonly Image _sheet;

    /// <summary>The sheet as it was drawn, and the accent it was drawn in, each color 0xRRGGBB.</summary>
    private readonly int[] _drawn;
    private readonly int _drawnRgb;
    private readonly int _drawnPressedRgb;

    /// <summary>The share of the two accent colors in each pixel: the accent's in bits 16 to 23, the pressed color's in bits 8 to 15.</summary>
    private readonly int[] _shares;

    private int _paintedRgb;
    private int _paintedPressedRgb;

    /// <param name="sheet">The skin's sheet, which the frames of the skin are regions of.</param>
    /// <param name="shares">The picture of the accent's shares, at the sheet's size.</param>
    /// <param name="drawnRgb">The accent the sheet is drawn in.</param>
    /// <param name="drawnPressedRgb">The color that accent lights up to under the finger.</param>
    /// <exception cref="ArgumentException">The two pictures are not of the same size.</exception>
    public AccentPainter(Image sheet, Image shares, int drawnRgb, int drawnPressedRgb)
    {
        if (sheet.Width != shares.Width || sheet.Height != shares.Height)
        {
            throw new ArgumentException($"the accent's picture is {shares.Width}x{shares.Height}, the sheet {sheet.Width}x{sheet.Height}.");
        }

        _sheet = sheet;
        _shares = shares.RawData;
        _drawn = new int[sheet.RawData.Length];
        Array.Copy(sheet.RawData, _drawn, _drawn.Length);
        _drawnRgb = drawnRgb;
        _drawnPressedRgb = drawnPressedRgb;
        _paintedRgb = drawnRgb;
        _paintedPressedRgb = drawnPressedRgb;
    }

    /// <summary>Paints the sheet in that accent. Nothing when it is the one painted already.</summary>
    public void Paint(int rgb, int pressedRgb)
    {
        if (rgb == _paintedRgb && pressedRgb == _paintedPressedRgb)
        {
            return;
        }

        int redStep = Channel(rgb, 16) - Channel(_drawnRgb, 16);
        int greenStep = Channel(rgb, 8) - Channel(_drawnRgb, 8);
        int blueStep = Channel(rgb, 0) - Channel(_drawnRgb, 0);
        int pressedRedStep = Channel(pressedRgb, 16) - Channel(_drawnPressedRgb, 16);
        int pressedGreenStep = Channel(pressedRgb, 8) - Channel(_drawnPressedRgb, 8);
        int pressedBlueStep = Channel(pressedRgb, 0) - Channel(_drawnPressedRgb, 0);

        int[] pixels = _sheet.RawData;
        for (int i = 0; i < pixels.Length; i++)
        {
            int shares = _shares[i];
            int share = Channel(shares, 16);
            int pressedShare = Channel(shares, 8);
            if ((share | pressedShare) == 0)
            {
                continue;
            }

            int drawn = _drawn[i];
            int red = Blend(Channel(drawn, 16), (share * redStep) + (pressedShare * pressedRedStep));
            int green = Blend(Channel(drawn, 8), (share * greenStep) + (pressedShare * pressedGreenStep));
            int blue = Blend(Channel(drawn, 0), (share * blueStep) + (pressedShare * pressedBlueStep));
            pixels[i] = (drawn & unchecked((int)0xFF000000)) | (red << 16) | (green << 8) | blue;
        }

        _paintedRgb = rgb;
        _paintedPressedRgb = pressedRgb;
    }

    private static int Channel(int color, int shift)
    {
        return (color >> shift) & 0xFF;
    }

    /// <summary>A channel moved by a step counted in 255ths, rounded to the nearest and kept in a byte.</summary>
    private static int Blend(int value, int step)
    {
        int moved = step >= 0 ? (step + 127) / 255 : -((-step + 127) / 255);
        return Math.Clamp(value + moved, 0, 255);
    }
}
