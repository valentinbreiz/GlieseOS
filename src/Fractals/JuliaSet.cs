using System;

namespace GlieseOS.Fractals;

/// <summary>The Julia set of a number.</summary>
internal sealed class JuliaSet : PlaneFractal
{
    private const int Iterations = 250;
    private const double BailOut = 2;

    private readonly double _real;
    private readonly double _imaginary;

    /// <param name="real">The number, by its real and its imaginary parts.</param>
    public JuliaSet(double real, double imaginary) : base("Julia Set", -1.5, -1.5, 3, 3, Iterations)
    {
        _real = real;
        _imaginary = imaginary;
    }

    protected override int ColorAt(double x, double y, out int iterations)
    {
        double real = x;
        double imaginary = y;
        double size = Math.Sqrt((real * real) + (imaginary * imaginary));
        double smooth = Math.Exp(-size);
        for (iterations = 0; iterations < MaxIterations; iterations++)
        {
            if (size >= BailOut)
            {
                return ColorPalette.Multicolored.ColorAt(smooth / MaxIterations);
            }

            double next = (real * real) - (imaginary * imaginary) + _real;
            imaginary = (2 * real * imaginary) + _imaginary;
            real = next;
            size = Math.Sqrt((real * real) + (imaginary * imaginary));
            smooth += Math.Exp(-size);
        }

        return ColorPalette.Multicolored.ColorAt(1);
    }
}
