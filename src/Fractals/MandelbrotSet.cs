using System;

namespace GlieseOS.Fractals;

/// <summary>A region of the Mandelbrot set.</summary>
internal sealed class MandelbrotSet : PlaneFractal
{
    /// <summary>A point that went that far from 0 does not come back.</summary>
    private const double BailOut = 20;

    private static readonly double s_logBailOut = Math.Log(BailOut);

    private readonly ColorPalette _palette;

    public MandelbrotSet(string name, double x, double y, double width, double height, int maxIterations, ColorPalette palette)
        : base(name, x, y, width, height, maxIterations)
    {
        _palette = palette;
    }

    protected override int ColorAt(double x, double y, out int iterations)
    {
        double real = x;
        double imaginary = y;
        for (iterations = 0; iterations < MaxIterations; iterations++)
        {
            double realSquared = real * real;
            double imaginarySquared = imaginary * imaginary;
            double squared = realSquared + imaginarySquared;
            if (squared > BailOut * BailOut)
            {
                double smooth = iterations - Math.Log2(Math.Log(Math.Sqrt(squared)) / s_logBailOut);
                return _palette.ColorAt(smooth / MaxIterations);
            }

            imaginary = (real * imaginary * 2) + y;
            real = realSquared - imaginarySquared + x;
        }

        return _palette.ColorAt(1);
    }
}
