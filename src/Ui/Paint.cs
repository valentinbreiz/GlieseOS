using System;
using System.Drawing;
using Cosmos.Kernel.System.Graphics;

namespace GlieseOS.Ui;

/// <summary>
/// The shapes of the watch's screens, with soft edges: a rectangle with round corners, which
/// is a pill or a disc when its corners are as round as it is high.
/// </summary>
internal static class Paint
{
    /// <summary>
    /// Fills a rectangle with round corners. A pixel on a corner's edge takes the color by how
    /// much of it the shape covers. What falls outside the canvas is left out.
    /// </summary>
    public static void FillRounded(Canvas canvas, int x, int y, int width, int height, int radius, Color color)
    {
        if (width <= 0 || height <= 0)
        {
            return;
        }

        radius = Math.Max(0, Math.Min(radius, Math.Min(width, height) / 2));
        canvas.DrawFilledRectangle(color, x, y + radius, width, height - (radius * 2));

        float inner = (radius - 0.5f) * (radius - 0.5f);
        float outer = (radius + 0.5f) * (radius + 0.5f);
        for (int row = 0; row < radius; row++)
        {
            int top = y + row;
            int bottom = y + height - 1 - row;
            float dy = radius - row - 0.5f;

            // From the corner inwards: nothing, then the edge, then the first pixel that is whole.
            int whole = radius;
            for (int column = 0; column < radius; column++)
            {
                float dx = radius - column - 0.5f;
                float squared = (dx * dx) + (dy * dy);
                if (squared <= inner)
                {
                    whole = column;
                    break;
                }

                if (squared >= outer)
                {
                    continue;
                }

                int alpha = (int)(((radius + 0.5f - MathF.Sqrt(squared)) * 255f) + 0.5f);
                if (alpha <= 0)
                {
                    continue;
                }

                Color edge = Color.FromArgb(Math.Min(alpha, 255), color);
                int left = x + column;
                int right = x + width - 1 - column;
                canvas.DrawPoint(edge, left, top);
                canvas.DrawPoint(edge, right, top);
                canvas.DrawPoint(edge, left, bottom);
                canvas.DrawPoint(edge, right, bottom);
            }

            int span = width - (whole * 2);
            if (span > 0)
            {
                canvas.DrawFilledRectangle(color, x + whole, top, span, 1);
                canvas.DrawFilledRectangle(color, x + whole, bottom, span, 1);
            }
        }
    }

    /// <summary>Fills a disc of that diameter, its top left corner at (x, y).</summary>
    public static void FillDisc(Canvas canvas, int x, int y, int diameter, Color color)
    {
        FillRounded(canvas, x, y, diameter, diameter, diameter / 2, color);
    }
}
