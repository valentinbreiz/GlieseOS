using System;
using System.Collections.Generic;

namespace GlieseOS.Fractals;

/// <summary>The Apollonian gasket: circles that touch in circles that touch, by a point sent from one to another at random.</summary>
internal sealed class ApollonianGasket : Fractal
{
    private const int Points = 100000;
    private const int PointsPerStep = 200;
    private const int Ways = 3;
    private const int Color = 0x00FF00;

    /// <summary>The square root of 3, and the radius of the circle that holds the figure.</summary>
    private const double Root = 1.7320508075688772;
    private const double OuterRadius = 2 + Root;

    public ApollonianGasket() : base("Apollonian Gasket")
    {
    }

    public override IEnumerator<float> Draw(FractalPlot plot, Random random)
    {
        double scale = plot.Radius / OuterRadius;
        double x = 0.2;
        double y = 0.3;
        for (int i = 0; i < Points; i++)
        {
            double away = 1 + Root - x;
            double distance = (away * away) + (y * y);
            double a = (3 * away / distance) - ((1 + Root) / (2 + Root));
            double b = 3 * y / distance;
            double squared = (a * a) + (b * b);
            double real = a / squared;
            double imaginary = -b / squared;
            switch (random.Next(Ways))
            {
                case 0:
                    x = a;
                    y = b;
                    break;
                case 1:
                    x = (-real / 2) - (imaginary * Root / 2);
                    y = (real * Root / 2) - (imaginary / 2);
                    break;
                default:
                    x = (-real / 2) + (imaginary * Root / 2);
                    y = (-real * Root / 2) - (imaginary / 2);
                    break;
            }

            plot.Put(plot.MiddleX + (x * scale), plot.MiddleY + (y * scale), Color);
            if (i % PointsPerStep == 0)
            {
                yield return (float)i / Points;
            }
        }
    }
}
