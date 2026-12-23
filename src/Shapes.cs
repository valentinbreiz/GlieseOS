using System;
using System.Drawing;
using Cosmos.Kernel.System.Graphics;

namespace GlieseOS;

/// <summary>
/// The shapes the watch draws itself, with soft edges: Cosmos's own circles have hard ones.
/// </summary>
internal static class Shapes
{
    /// <summary>
    /// Draws a ring, its center on the corner four pixels share: a pixel takes the color by
    /// how much of it the ring covers. What falls outside the canvas is left out.
    /// </summary>
    public static void DrawRing(Canvas canvas, int centerX, int centerY, int outerRadius, int thickness, Color color)
    {
        float half = thickness / 2f;
        float middle = outerRadius - half;

        // No pixel nearer the center than the first bound, or farther than the second, is covered.
        int inner = Math.Max(0, outerRadius - thickness - 1);
        float innerSquared = inner * inner;
        float outerSquared = (outerRadius + 1) * (outerRadius + 1);

        for (int y = centerY - outerRadius - 1; y <= centerY + outerRadius; y++)
        {
            float dy = y + 0.5f - centerY;
            for (int x = centerX - outerRadius - 1; x <= centerX + outerRadius; x++)
            {
                float dx = x + 0.5f - centerX;
                float squared = (dx * dx) + (dy * dy);
                if (squared < innerSquared || squared > outerSquared)
                {
                    continue;
                }

                float coverage = 0.5f + half - MathF.Abs(MathF.Sqrt(squared) - middle);
                if (coverage <= 0f)
                {
                    continue;
                }

                int alpha = coverage >= 1f ? 255 : (int)((coverage * 255f) + 0.5f);
                canvas.DrawPoint(Color.FromArgb(alpha, color), x, y);
            }
        }
    }
}
