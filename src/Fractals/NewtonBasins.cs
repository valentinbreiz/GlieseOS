using System;

namespace GlieseOS.Fractals;

/// <summary>Newton's method on a polynomial from each point: the color says which root it ends at, and how soon.</summary>
internal sealed class NewtonBasins : PlaneFractal
{
    private const double BailOut = 1E15;
    private const double Reached = 1E-15;
    private const int Whole = 255;

    /// <summary>Half the square root of 3: the sine of a third of a turn.</summary>
    private const double ThirdSine = 0.86602540378443865;

    /// <summary>The polynomial's coefficients, the constant first.</summary>
    private readonly double[] _polynomial;

    public NewtonBasins(int maxIterations, params double[] polynomial) : base("Newton Basins", -2, -1.5, 4, 3, maxIterations)
    {
        _polynomial = polynomial;
    }

    protected override int ColorAt(double x, double y, out int iterations)
    {
        double real = x;
        double imaginary = y;
        double moved = Math.Sqrt((x * x) + (y * y));
        double size = moved;
        for (iterations = 0; iterations < MaxIterations && size < BailOut && moved > Reached; iterations++)
        {
            // The polynomial and its derivative, by Horner's rule.
            double valueReal = 0;
            double valueImaginary = 0;
            double slopeReal = 0;
            double slopeImaginary = 0;
            for (int i = _polynomial.Length - 1; i >= 0; i--)
            {
                double kept = (slopeReal * real) - (slopeImaginary * imaginary) + valueReal;
                slopeImaginary = (slopeReal * imaginary) + (slopeImaginary * real) + valueImaginary;
                slopeReal = kept;
                kept = (valueReal * real) - (valueImaginary * imaginary) + _polynomial[i];
                valueImaginary = (valueReal * imaginary) + (valueImaginary * real);
                valueReal = kept;
            }

            double divisor = (slopeReal * slopeReal) + (slopeImaginary * slopeImaginary);
            double stepReal = ((valueReal * slopeReal) + (valueImaginary * slopeImaginary)) / divisor;
            double stepImaginary = ((valueImaginary * slopeReal) - (valueReal * slopeImaginary)) / divisor;
            real -= stepReal;
            imaginary -= stepImaginary;
            moved = Math.Sqrt((stepReal * stepReal) + (stepImaginary * stepImaginary));
            size = Math.Sqrt((real * real) + (imaginary * imaginary));
        }

        return ColorOf(real, imaginary, size, (double)(MaxIterations - iterations) / MaxIterations);
    }

    /// <summary>The color of where a point ended: its direction from 0 gives the hue.</summary>
    private static int ColorOf(double real, double imaginary, double size, double brightness)
    {
        // No direction: the point ended at 0, or its last step had no end.
        bool none = !(size > 0) || double.IsInfinity(size);
        double sine = none ? 0 : imaginary / size;
        double cosine = none ? 1 : real / size;
        return FractalPlot.Rgb(
            Part(brightness, (-0.5 * sine) - (ThirdSine * cosine)),
            Part(brightness, sine),
            Part(brightness, (-0.5 * sine) + (ThirdSine * cosine)));
    }

    private static int Part(double brightness, double sine)
    {
        return Math.Clamp((int)(Whole * brightness * ((sine / 2) + 0.5)), 0, Whole);
    }
}
