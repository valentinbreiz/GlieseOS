using System;
using System.Collections.Generic;

namespace GlieseOS.Fractals;

/// <summary>
/// A figure of Beautiful Fractals, Alex Titarenko's screensaver
/// (https://github.com/alex-titarenko/beautifulfractals, under the MIT license:
/// Resources/Fractals/LICENSE.md). The figures of this folder are its own
/// (BeautifulFractals.Core/Fractals), with three differences: they are drawn a little at a
/// time, since the system reads the finger in between, to fill the plot they are given, and all
/// over it at once, where the screensaver goes from one edge to the other.
/// </summary>
internal abstract class Fractal
{
    public string Name { get; }

    protected Fractal(string name)
    {
        Name = name;
    }

    /// <summary>
    /// Draws the figure on a plot that was cleared. Each step of what is returned draws a
    /// little, well under a millisecond of work, and says how far the drawing is, from 0 to 1.
    /// </summary>
    /// <param name="random">Where the figures that are of chance take it.</param>
    public abstract IEnumerator<float> Draw(FractalPlot plot, Random random);

    /// <summary>The numbers from 0, that many, in an order taken at random.</summary>
    protected static int[] AnyOrder(int count, Random random)
    {
        int[] order = new int[count];
        for (int i = 0; i < count; i++)
        {
            order[i] = i;
        }

        random.Shuffle(order);
        return order;
    }

    /// <summary>A color taken at random, its strongest part whole: a dark one would not show on black.</summary>
    protected static int AnyColor(Random random)
    {
        const int Whole = 255;
        int red = random.Next(Whole);
        int green = random.Next(Whole);
        int blue = random.Next(Whole);
        int strongest = Math.Max(1, Math.Max(red, Math.Max(green, blue)));
        return FractalPlot.Rgb(red * Whole / strongest, green * Whole / strongest, blue * Whole / strongest);
    }
}
