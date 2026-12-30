using System;
using System.Collections.Generic;
using System.Numerics;

namespace GlieseOS.Fractals;

/// <summary>Cantor's set: a line, and under it the same without its middle third, and so on.</summary>
internal sealed class CantorSet : Fractal
{
    private const int Levels = 7;
    private const int Growths = 120;
    private const double LineHeight = 10;
    private const int Color = 0x00FF00;

    public CantorSet() : base("Cantor Set")
    {
    }

    public override IEnumerator<float> Draw(FractalPlot plot, Random random)
    {
        // As wide as the circle is where the first line is, which is the widest and the highest.
        double above = Levels * LineHeight;
        double whole = 2 * Math.Sqrt((plot.Radius * plot.Radius) - (above * above));

        // Each line has two under it, on that many levels. They all grow at once from their
        // middles. One too short to be seen growing comes whole, at a time of its own.
        int[] times = AnyOrder((1 << Levels) - 1, random);
        for (int growth = 1; growth <= Growths; growth++)
        {
            for (int line = 0; line < times.Length; line++)
            {
                // Line 0 is the first, and lines 2n + 1 and 2n + 2 are those under line n: the
                // bits of the number after it, but the highest, say which way to go from the first.
                int level = BitOperations.Log2((uint)line + 1);
                double width = whole;
                double x = plot.MiddleX - (whole / 2);
                for (int bit = level - 1; bit >= 0; bit--)
                {
                    width /= 3;
                    x += (((line + 1) >> bit) & 1) * 2 * width;
                }

                double y = plot.MiddleY - above + (LineHeight / 2) + (level * LineHeight * 2);
                if (width >= LineHeight)
                {
                    double grown = width * growth / Growths;
                    plot.Fill(x + ((width - grown) / 2), y, grown, LineHeight, Color);
                }
                else if ((times[line] * Growths / times.Length) + 1 == growth)
                {
                    plot.Fill(x, y, width, LineHeight, Color);
                }
            }

            yield return (float)growth / Growths;
        }
    }
}
