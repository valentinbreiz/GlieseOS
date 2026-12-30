using System;
using System.Collections.Generic;

namespace GlieseOS.Fractals;

/// <summary>Cantor's dust: the four corners of a square, then the four of each, and so on, the last alone painted.</summary>
internal sealed class CantorDust : Fractal
{
    private const int Levels = 5;
    private const int Corners = 4;
    private const int Color = 0x00FF00;

    public CantorDust() : base("Cantor Dust")
    {
    }

    public override IEnumerator<float> Draw(FractalPlot plot, Random random)
    {
        // The largest square the circle holds.
        double whole = plot.Radius * Math.Sqrt(2);
        int[] order = AnyOrder((int)Math.Pow(Corners, Levels), random);
        for (int drawn = 0; drawn < order.Length; drawn++)
        {
            // Each digit of a grain's number, in base 4, is the corner it is in, the largest square's first.
            double side = whole;
            double x = plot.MiddleX - (whole / 2);
            double y = plot.MiddleY - (whole / 2);
            int number = order[drawn];
            for (int level = 0; level < Levels; level++)
            {
                side /= 3;
                x += number % Corners % 2 * 2 * side;
                y += number % Corners / 2 * 2 * side;
                number /= Corners;
            }

            plot.Fill(x, y, side, side, Color);
            yield return (float)(drawn + 1) / order.Length;
        }
    }
}
