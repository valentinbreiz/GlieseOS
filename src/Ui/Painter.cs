using System;
using Cosmos.Kernel.System.Graphics;

namespace GlieseOS.Ui;

/// <summary>
/// What a block draws with: the canvas of the watch's panel, and how wide a row can be at a
/// height of it. The panel is round, so a row is as wide as the circle leaves room for where
/// it sits: the widest in the middle, narrower towards the top and the bottom.
/// </summary>
internal sealed class Painter
{
    /// <summary>The space kept between a row and the edge of the panel.</summary>
    private const int EdgeInset = 12;

    /// <summary>The space kept on each side of the widest row.</summary>
    private const int SideMargin = 24;

    /// <summary>A row near the top or the bottom is never narrower than this: the panel's edge cuts it.</summary>
    private const int MinWidth = 140;

    public Canvas Canvas { get; }

    /// <summary>The panel's width and height: the diameter of the circle it shows.</summary>
    public int Size { get; }

    /// <summary>The widest a row gets.</summary>
    public int MaxWidth { get; }

    /// <summary>
    /// Where the middle of what is drawn is, across the panel: the panel's own, but while a
    /// finger pulls the screen aside to leave it.
    /// </summary>
    public int CenterX { get; set; }

    public Painter(Canvas canvas, int size)
    {
        Canvas = canvas;
        Size = size;
        MaxWidth = size - (SideMargin * 2);
        CenterX = size / 2;
    }

    /// <summary>How wide a row of that height is when its top is there on the panel.</summary>
    public int WidthAt(int top, int height)
    {
        int radius = Size / 2;

        // Between the row's middle and its far edge: its round corners then stay in the circle.
        int distance = Math.Abs(top + (height / 2) - radius) + (height / 4);
        if (distance >= radius)
        {
            return MinWidth;
        }

        int half = (int)MathF.Sqrt((radius * radius) - (distance * distance)) - EdgeInset;
        return Math.Clamp(half * 2, MinWidth, MaxWidth);
    }
}
