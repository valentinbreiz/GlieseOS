using System;
using System.Collections.Generic;

namespace GlieseOS.Fractals;

/// <summary>
/// A figure that is a color for each point of the plane, worked out by repeating a formula
/// from there: a region of the plane fills the panel. It is looked at first on a pixel out of
/// many, and grows from all of those at once (<see cref="PixelFront"/>).
/// </summary>
internal abstract class PlaneFractal : Fractal
{
    /// <summary>How many times the formula is worked out in a step, and what a pixel costs beside it.</summary>
    private const int TimesPerStep = 2000;
    private const int TimesPerPixel = 10;

    /// <summary>The pixels looked at first are that far from each other, across and down.</summary>
    private const int Spacing = 8;

    /// <summary>A color whose strongest part is under that is not seen on black: showing it is no progress.</summary>
    private const int DarkPart = 12;

    private readonly double _x;
    private readonly double _y;
    private readonly double _width;
    private readonly double _height;

    /// <summary>The most times the formula is repeated for a point.</summary>
    protected int MaxIterations { get; }

    protected PlaneFractal(string name, double x, double y, double width, double height, int maxIterations) : base(name)
    {
        _x = x;
        _y = y;
        _width = width;
        _height = height;
        MaxIterations = maxIterations;
    }

    public override IEnumerator<float> Draw(FractalPlot plot, Random random)
    {
        PixelFront front = plot.Front;
        front.Clear();
        int size = plot.Size;
        int times = 0;

        // How many pixels will be seen, by those looked at first: the figure then takes the
        // time it is given, however much of it is dark.
        int visible = 0;
        for (int row = Spacing / 2; row < size; row += Spacing)
        {
            for (int column = Spacing / 2; column < size; column += Spacing)
            {
                times += Look(plot, column, row, random, out bool isSeen);
                visible += isSeen ? Spacing * Spacing : 0;
                if (times >= TimesPerStep)
                {
                    times = 0;
                    yield return 0f;
                }
            }
        }

        int shown = 0;
        while (front.TryTake(out int pixel, out int rgb))
        {
            int row = pixel / size;
            int column = pixel % size;
            plot.Put(column, row, rgb);
            shown += IsSeen(rgb) ? 1 : 0;
            times += TimesPerPixel;
            times += Look(plot, column - 1, row, random, out _);
            times += Look(plot, column + 1, row, random, out _);
            times += Look(plot, column, row - 1, random, out _);
            times += Look(plot, column, row + 1, random, out _);
            if (times >= TimesPerStep)
            {
                times = 0;
                yield return Math.Min(1f, (float)shown / Math.Max(1, visible));
            }
        }
    }

    /// <summary>Works out the color of a pixel of the circle that has none, and adds it to those to be shown.</summary>
    /// <returns>How many times the formula was repeated.</returns>
    private int Look(FractalPlot plot, int column, int row, Random random, out bool isSeen)
    {
        isSeen = false;
        int size = plot.Size;
        int pixel = (row * size) + column;
        if (!plot.Holds(column, row) || !plot.Front.IsNew(pixel))
        {
            return 0;
        }

        // The whole region shows, in the middle of what the square shows of the plane.
        double step = Math.Max(_width / size, _height / size);
        double left = _x - (((size * step) - _width) / 2);
        double top = _y - (((size * step) - _height) / 2);
        int rgb = ColorAt(left + (column * step), top + (row * step), out int iterations);
        plot.Front.Add(pixel, rgb, iterations, iterations >= MaxIterations, random);
        isSeen = IsSeen(rgb);
        return iterations;
    }

    private static bool IsSeen(int rgb)
    {
        return ((rgb >> 16) & 0xFF) >= DarkPart || ((rgb >> 8) & 0xFF) >= DarkPart || (rgb & 0xFF) >= DarkPart;
    }

    /// <summary>The color of a point, as 0xRRGGBB.</summary>
    /// <param name="iterations">How many times the formula was repeated.</param>
    protected abstract int ColorAt(double x, double y, out int iterations);
}
