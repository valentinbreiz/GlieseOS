using System;
using System.Drawing;
using Cosmos.Kernel.System.Graphics;

namespace GlieseOS;

/// <summary>
/// The shapes the watch draws itself, with soft edges: Cosmos's own circles have hard ones.
/// </summary>
internal static class Shapes
{
    /// <summary>A pixel of a bolt is looked at that many times each way, for its edges to be soft.</summary>
    private const int Looks = 4;

    /// <summary>The corners of a bolt, across and down, in hundredths of its width and of its height.</summary>
    private static readonly int[] s_boltAcross = [66, 4, 44, 32, 96, 56];
    private static readonly int[] s_boltDown = [0, 58, 58, 100, 40, 40];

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
    /// <summary>Fills a bolt of that size, its top left corner at (x, y).</summary>
    public static void FillBolt(Canvas canvas, int x, int y, int width, int height, Color color)
    {
        for (int row = 0; row < height; row++)
        {
            for (int column = 0; column < width; column++)
            {
                int inside = 0;
                for (int look = 0; look < Looks * Looks; look++)
                {
                    float across = (column + (((look % Looks) + 0.5f) / Looks)) * 100f / width;
                    float down = (row + (((look / Looks) + 0.5f) / Looks)) * 100f / height;
                    inside += IsInBolt(across, down) ? 1 : 0;
                }

                if (inside > 0)
                {
                    canvas.DrawPoint(Color.FromArgb(inside * 255 / (Looks * Looks), color), x + column, y + row);
                }
            }
        }
    }

    /// <summary>Whether a line from that point to the right crosses the bolt's edge an odd number of times.</summary>
    private static bool IsInBolt(float across, float down)
    {
        bool inside = false;
        for (int i = 0; i < s_boltAcross.Length; i++)
        {
            int next = (i + 1) % s_boltAcross.Length;
            float start = s_boltDown[i];
            float end = s_boltDown[next];
            if ((start > down) != (end > down) && across < s_boltAcross[i] + ((down - start) * (s_boltAcross[next] - s_boltAcross[i]) / (end - start)))
            {
                inside = !inside;
            }
        }

        return inside;
    }
}
