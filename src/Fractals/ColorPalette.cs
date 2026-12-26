using System;

namespace GlieseOS.Fractals;

/// <summary>The colors a set is painted in: a few, each at its place, and what is between two of them.</summary>
internal sealed class ColorPalette
{
    public static readonly ColorPalette Rainbow = new(
        new(0xFF00FF, 0.0), new(0x000000, 0.142), new(0xFF0000, 0.285), new(0xFFFF00, 0.428),
        new(0x00FF00, 0.571), new(0x00FFFF, 0.714), new(0x0000FF, 0.857), new(0xFF00FF, 1.0));

    public static readonly ColorPalette OrangeBlue = new(
        new(0x000000, 0.0), new(0xFF5000, 0.2), new(0xFFFF00, 0.4), new(0xFFFFFF, 0.6), new(0x0000FF, 0.8), new(0x000000, 1.0));

    public static readonly ColorPalette Monochrome = new(
        new(0x000000, 0.0), new(0xFFFFFF, 0.5), new(0x000000, 1.0));

    public static readonly ColorPalette Multicolored = new(
        new(0x000000, 0.0), new(0x0000FF, 0.068333), new(0x00FFFF, 0.13667), new(0xFFFFFF, 0.16667), new(0xFF0000, 0.26667),
        new(0x000000, 1 / 3.0), new(0xFFFFFF, 0.5), new(0x00FF00, 0.54167), new(0x000000, 2 / 3.0), new(0xFF5000, 0.74167),
        new(0xFFFF00, 0.80334), new(0xFFFFFF, 0.83334), new(0xFF00FF, 0.91667), new(0x000000, 1.0));

    private readonly ColorTransition[] _transitions;

    /// <param name="transitions">The colors in the order of their places, the first at 0 and the last at 1.</param>
    private ColorPalette(params ColorTransition[] transitions)
    {
        _transitions = transitions;
    }

    /// <summary>The color at a place, from 0 to 1, as 0xRRGGBB.</summary>
    public int ColorAt(double place)
    {
        // Not a number is taken for 0.
        double value = place > 0 ? Math.Min(place, 1) : 0;
        int next = 1;
        while (next < _transitions.Length && value >= _transitions[next].Position)
        {
            next++;
        }

        ColorTransition from = _transitions[next - 1];
        if (next == _transitions.Length)
        {
            return from.Rgb;
        }

        ColorTransition to = _transitions[next];
        double way = (value - from.Position) / (to.Position - from.Position);
        return FractalPlot.Rgb(Between(from.Rgb >> 16, to.Rgb >> 16, way), Between(from.Rgb >> 8, to.Rgb >> 8, way), Between(from.Rgb, to.Rgb, way));
    }

    /// <summary>What is that far from one part of a color to another, each in the low byte of its number.</summary>
    private static int Between(int from, int to, double way)
    {
        int start = from & 0xFF;
        return (int)(start + (way * ((to & 0xFF) - start)));
    }
}
