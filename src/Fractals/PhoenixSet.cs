using System;

namespace GlieseOS.Fractals;

/// <summary>The Phoenix set: a Julia set whose formula looks at the point before the last too.</summary>
internal sealed class PhoenixSet : PlaneFractal
{
    private const int Iterations = 120;
    private const double BailOut = 1E20;

    private readonly double _constant;
    private readonly double _factor;

    /// <param name="constant">What the formula adds.</param>
    /// <param name="factor">How much of the point before the last it adds.</param>
    public PhoenixSet(double constant, double factor) : base("Phoenix Set", -1, -1.5, 2.5, 3, Iterations)
    {
        _constant = constant;
        _factor = factor;
    }

    protected override int ColorAt(double x, double y, out int iterations)
    {
        double real = x;
        double imaginary = y;
        double lastReal = x;
        double lastImaginary = y;
        double size = Math.Sqrt((real * real) + (imaginary * imaginary));
        double smooth = Math.Exp(-size);
        for (iterations = 0; iterations < MaxIterations; iterations++)
        {
            if (!(size < BailOut))
            {
                return ColorPalette.Multicolored.ColorAt(smooth / MaxIterations);
            }

            double nextReal = (real * real) - (imaginary * imaginary) + _constant + (_factor * lastReal);
            double nextImaginary = (2 * real * imaginary) + (_factor * lastImaginary);
            lastReal = real;
            lastImaginary = imaginary;
            real = nextReal;
            imaginary = nextImaginary;
            size = Math.Sqrt((real * real) + (imaginary * imaginary));
            smooth += Math.Exp(-size);
        }

        return ColorPalette.Multicolored.ColorAt(1);
    }
}
