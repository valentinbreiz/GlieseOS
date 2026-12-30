using System;

namespace GlieseOS.Fractals;

/// <summary>
/// What a figure is drawn on: the whole of a rectangle, or the circle a watch's panel shows of
/// a square (<see cref="Round"/>). Its pixels are kept from one frame to the next, so that a
/// figure adds to them.
/// <para>
/// The time is written over the figure, in white: no color is lighter than half of white, so
/// that it is read on any. The dark colors are as the figure has them.
/// </para>
/// </summary>
internal sealed class FractalPlot
{
    private const int Opaque = unchecked((int)0xFF000000);

    /// <summary>What a figure leaves free at the edge of the circle, as a part of its radius.</summary>
    private const double Margin = 0.04;

    /// <summary>Up to that, a color's strongest part is kept. The rest of the way to 255 is made to end at 127.</summary>
    private const int KeptPart = 63;
    private const int Narrowing = 3;

    /// <summary>Half the width of the circle at each row, null for a plot that shows whole.</summary>
    private readonly int[]? _halves;

    public int Width { get; }

    public int Height { get; }

    /// <summary>The pixels, row after row, each opaque.</summary>
    public int[] Pixels { get; }

    /// <summary>What a figure that is a color for each pixel has still to show. It is kept from one figure to the next.</summary>
    public PixelFront Front { get; }

    /// <summary>Where the middle of the plot is, across and down.</summary>
    public double MiddleX => Width / 2.0;

    public double MiddleY => Height / 2.0;

    /// <summary>The radius of the circle a figure that has an outline is drawn within: the largest the plot holds, less the margin.</summary>
    public double Radius => Math.Min(Width, Height) / 2.0 * (1.0 - Margin);

    /// <summary>A plot that shows whole.</summary>
    public FractalPlot(int width, int height) : this(width, height, null)
    {
    }

    private FractalPlot(int width, int height, int[]? halves)
    {
        Width = width;
        Height = height;
        Pixels = new int[width * height];
        Front = new PixelFront(width * height);
        _halves = halves;
        Clear();
    }

    /// <summary>The plot of a round panel of that size.</summary>
    public static FractalPlot Round(int size)
    {
        int[] halves = new int[size];
        double middle = size / 2.0;
        for (int row = 0; row < size; row++)
        {
            double down = row + 0.5 - middle;
            halves[row] = (int)Math.Ceiling(Math.Sqrt((middle * middle) - (down * down)));
        }

        return new FractalPlot(size, size, halves);
    }

    /// <summary>A color as the plot takes it: 0xRRGGBB.</summary>
    public static int Rgb(int red, int green, int blue)
    {
        return (red << 16) | (green << 8) | blue;
    }

    public void Clear()
    {
        Array.Fill(Pixels, Opaque);
    }

    /// <summary>Whether a pixel is one the plot shows.</summary>
    public bool Holds(int x, int y)
    {
        if ((uint)x >= (uint)Width || (uint)y >= (uint)Height)
        {
            return false;
        }

        return _halves is null || (x >= (Width / 2) - _halves[y] && x < (Width / 2) + _halves[y]);
    }

    /// <summary>Colors a pixel. What is off the plot is left out.</summary>
    public void Put(int x, int y, int rgb)
    {
        if ((uint)x < (uint)Width && (uint)y < (uint)Height)
        {
            Pixels[(y * Width) + x] = Opaque | Subdue(rgb);
        }
    }

    /// <summary>A color made dark enough to have white text over it, of the same hue.</summary>
    private static int Subdue(int rgb)
    {
        int red = (rgb >> 16) & 0xFF;
        int green = (rgb >> 8) & 0xFF;
        int blue = rgb & 0xFF;
        int strongest = Math.Max(red, Math.Max(green, blue));
        if (strongest <= KeptPart)
        {
            return rgb;
        }

        int wanted = KeptPart + ((strongest - KeptPart) / Narrowing);
        return Rgb(red * wanted / strongest, green * wanted / strongest, blue * wanted / strongest);
    }

    /// <summary>Colors the pixel a point is in.</summary>
    public void Put(double x, double y, int rgb)
    {
        Put((int)Math.Floor(x), (int)Math.Floor(y), rgb);
    }

    /// <summary>Draws a line, one pixel wide.</summary>
    public void Line(double x1, double y1, double x2, double y2, int rgb)
    {
        double across = x2 - x1;
        double down = y2 - y1;
        int steps = (int)Math.Ceiling(Math.Max(Math.Abs(across), Math.Abs(down)));
        for (int i = 0; i < steps; i++)
        {
            Put(x1 + (across * i / steps), y1 + (down * i / steps), rgb);
        }

        Put(x2, y2, rgb);
    }

    /// <summary>Fills a rectangle, a pixel wide and high at least.</summary>
    public void Fill(double x, double y, double width, double height, int rgb)
    {
        int left = (int)Math.Round(x);
        int top = (int)Math.Round(y);
        int right = Math.Max(left + 1, (int)Math.Round(x + width));
        int bottom = Math.Max(top + 1, (int)Math.Round(y + height));
        for (int row = top; row < bottom; row++)
        {
            for (int column = left; column < right; column++)
            {
                Put(column, row, rgb);
            }
        }
    }
}
