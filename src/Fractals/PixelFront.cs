using System;
using System.Collections.Generic;

namespace GlieseOS.Fractals;

/// <summary>
/// The pixels of a <see cref="PlaneFractal"/> whose color is known and that are still to be
/// shown, next to those that are. The one whose formula was repeated the most comes first, give
/// or take some chance: a figure grows from its finest parts, wherever they are, into the
/// plain ones, and no edge of it is seen going across the plot.
/// </summary>
internal sealed class PixelFront
{
    /// <summary>How many places one repetition is worth: chance decides between them.</summary>
    private const int PlacesPerTime = 256;

    /// <summary>How much of its place a pixel can lose by chance.</summary>
    private const double Chance = 0.5;

    /// <summary>One pixel in that many has room to wait. No figure has more waiting than a third of them.</summary>
    private const int Room = 2;

    private readonly bool[] _known;
    private readonly PriorityQueue<(int Pixel, int Rgb), int> _waiting;

    /// <param name="pixels">How many pixels the plot has.</param>
    public PixelFront(int pixels)
    {
        _known = new bool[pixels];
        _waiting = new PriorityQueue<(int Pixel, int Rgb), int>(pixels / Room);
    }

    public void Clear()
    {
        Array.Clear(_known);
        _waiting.Clear();
    }

    /// <returns>False when the pixel was already added since the front was cleared.</returns>
    public bool IsNew(int pixel)
    {
        return !_known[pixel];
    }

    /// <param name="iterations">How many times the formula was repeated.</param>
    /// <param name="isLast">Whether it comes after all those that are not: what is inside of the set is plain, however long it took.</param>
    public void Add(int pixel, int rgb, int iterations, bool isLast, Random random)
    {
        _known[pixel] = true;
        int place = isLast
            ? random.Next(PlacesPerTime)
            : -(int)((iterations + 1) * PlacesPerTime * (1 - (Chance * random.NextDouble())));
        _waiting.Enqueue((pixel, rgb), place);
    }

    /// <returns>False once none is left.</returns>
    public bool TryTake(out int pixel, out int rgb)
    {
        bool taken = _waiting.TryDequeue(out (int Pixel, int Rgb) next, out _);
        (pixel, rgb) = next;
        return taken;
    }
}
