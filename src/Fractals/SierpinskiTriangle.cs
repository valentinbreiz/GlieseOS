using System;
using System.Collections.Generic;

namespace GlieseOS.Fractals;

/// <summary>Sierpinski's triangle: a triangle, and one at each of its corners half as large, and so on.</summary>
internal sealed class SierpinskiTriangle : Fractal
{
    private const int Levels = 8;
    private const int TrianglesPerStep = 2;
    private const int Corners = 3;

    /// <summary>Half the square root of 3: the sine of a third of a turn.</summary>
    private const double ThirdSine = 0.86602540378443865;

    public SierpinskiTriangle() : base("Sierpinski Triangle")
    {
    }

    public override IEnumerator<float> Draw(FractalPlot plot, Random random)
    {
        int count = ((int)Math.Pow(Corners, Levels) - 1) / (Corners - 1);
        int drawn = 0;
        for (int level = 0; level < Levels; level++)
        {
            // From the largest triangles to the smallest, those of a size in any order.
            foreach (int triangle in AnyOrder((int)Math.Pow(Corners, level), random))
            {
                // A triangle is known by the circle around it: the first is the largest the circle
                // of the panel holds, a corner up. Each digit of a triangle's number, in base 3,
                // is the corner it is at, the largest triangle's first.
                double x = plot.Middle;
                double y = plot.Middle;
                double radius = plot.Radius;
                int number = triangle;
                for (int i = 0; i < level; i++)
                {
                    int corner = number % Corners;
                    radius /= 2;
                    x += (corner - 1) * radius * ThirdSine;
                    y += corner == 1 ? -radius : radius / 2;
                    number /= Corners;
                }

                int color = AnyColor(random);
                double half = radius * ThirdSine;
                double bottom = y + (radius / 2);
                plot.Line(x, y - radius, x + half, bottom, color);
                plot.Line(x + half, bottom, x - half, bottom, color);
                plot.Line(x - half, bottom, x, y - radius, color);
                drawn++;
                if (drawn % TrianglesPerStep == 0)
                {
                    yield return (float)drawn / count;
                }
            }
        }
    }
}
