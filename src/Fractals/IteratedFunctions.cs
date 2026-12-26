using System;
using System.Collections.Generic;

namespace GlieseOS.Fractals;

/// <summary>
/// An iterated function system: a point goes from place to place by a function taken at
/// random each time, and where it goes is the figure. Each function has a color.
/// </summary>
internal sealed class IteratedFunctions : Fractal
{
    private const int MeasuredPoints = 100000;
    private const int DrawnPoints = 500000;
    private const int PointsPerStep = 500;

    /// <summary>The first points are on their way to the figure, and not of it.</summary>
    private const int FirstPoints = 20;

    // What is done with the points, in turn: the same points each time.
    private const int BoxPass = 0;
    private const int CirclePass = 1;
    private const int DrawPass = 2;
    private const int Seed = 0;

    private readonly AffineMap[] _functions;

    public IteratedFunctions(string name, params AffineMap[] functions) : base(name)
    {
        _functions = functions;
    }

    public override IEnumerator<float> Draw(FractalPlot plot, Random random)
    {
        int[] colors = new int[_functions.Length];
        for (int i = 0; i < colors.Length; i++)
        {
            colors[i] = AnyColor(random);
        }

        FractalExtent extent = new(plot);
        for (int pass = BoxPass; pass <= DrawPass; pass++)
        {
            Random chances = new(Seed);
            int count = pass == DrawPass ? DrawnPoints : MeasuredPoints;
            double x = 0;
            double y = 0;
            for (int i = 0; i < count; i++)
            {
                int taken = Take(chances.NextDouble());
                AffineMap function = _functions[taken];
                double nextX = (function.A * x) + (function.B * y) + function.E;
                y = (function.C * x) + (function.D * y) + function.F;
                x = nextX;

                if (i % PointsPerStep == 0)
                {
                    yield return pass == DrawPass ? (float)i / count : 0f;
                }

                if (i < FirstPoints)
                {
                    continue;
                }

                // Up is up in the figure, and down on the plot.
                if (pass == BoxPass)
                {
                    extent.AddToBox(x, -y);
                }
                else if (pass == CirclePass)
                {
                    extent.AddToCircle(x, -y);
                }
                else
                {
                    plot.Put(extent.X(x), extent.Y(-y), colors[taken]);
                }
            }
        }
    }

    /// <summary>The function a chance falls on.</summary>
    private int Take(double chance)
    {
        double sum = 0;
        for (int i = 0; i < _functions.Length; i++)
        {
            sum += _functions[i].Chance;
            if (chance <= sum)
            {
                return i;
            }
        }

        // The chances add up to a little less than 1.
        return _functions.Length - 1;
    }
}
