using System;
using System.Collections.Generic;

namespace GlieseOS.Fractals;

/// <summary>Barry Martin's Hopalong: a point that hops from place to place by a formula of three numbers.</summary>
internal sealed class Hopalong : Fractal
{
    private const int Points = 100000;
    private const int PointsPerStep = 500;
    private const int Color = 0x00FF00;

    // What is done with the points, in turn: the same points each time.
    private const int BoxPass = 0;
    private const int CirclePass = 1;
    private const int DrawPass = 2;

    private readonly double _a;
    private readonly double _b;
    private readonly double _c;

    public Hopalong(double a, double b, double c) : base("Hopalong")
    {
        _a = a;
        _b = b;
        _c = c;
    }

    public override IEnumerator<float> Draw(FractalPlot plot, Random random)
    {
        FractalExtent extent = new(plot);
        for (int pass = BoxPass; pass <= DrawPass; pass++)
        {
            double x = 0;
            double y = 0;
            for (int i = 0; i < Points; i++)
            {
                double hop = Math.Sqrt(Math.Abs((_b * x) - _c));
                double nextX = x >= 0 ? y - hop : y + hop;
                y = _a - x;
                x = nextX;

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
                    plot.Put(extent.X(x), extent.Y(-y), Color);
                }

                if (i % PointsPerStep == 0)
                {
                    yield return pass == DrawPass ? (float)i / Points : 0f;
                }
            }
        }
    }
}
