using System;
using System.Collections.Generic;

namespace GlieseOS.Fractals;

/// <summary>Sierpinski's carpet: a square whose middle ninth is painted, and so on in the eight around it.</summary>
internal sealed class SierpinskiCarpet : Fractal
{
    private const int Levels = 5;
    private const int SquaresPerStep = 4;
    private const int Thirds = 3;

    /// <summary>The squares around the one in the middle.</summary>
    private const int Around = 8;

    public SierpinskiCarpet() : base("Sierpinski Carpet")
    {
    }

    public override IEnumerator<float> Draw(FractalPlot plot, Random random)
    {
        // The largest square the circle holds.
        double whole = plot.Radius * Math.Sqrt(2);
        int count = ((int)Math.Pow(Around, Levels) - 1) / (Around - 1);
        int drawn = 0;
        for (int level = 0; level < Levels; level++)
        {
            // From the largest squares to the smallest, those of a size in any order.
            foreach (int square in AnyOrder((int)Math.Pow(Around, level), random))
            {
                // Each digit of a square's number, in base 8, is the ninth it is in, the largest square's first.
                double side = whole;
                double x = plot.MiddleX - (whole / 2);
                double y = plot.MiddleY - (whole / 2);
                int number = square;
                for (int i = 0; i < level; i++)
                {
                    int ninth = number % Around;
                    ninth += ninth >= Around / 2 ? 1 : 0;
                    side /= Thirds;
                    x += ninth % Thirds * side;
                    y += ninth / Thirds * side;
                    number /= Around;
                }

                double third = side / Thirds;
                plot.Fill(x + third, y + third, third, third, AnyColor(random));
                drawn++;
                if (drawn % SquaresPerStep == 0)
                {
                    yield return (float)drawn / count;
                }
            }
        }
    }
}
