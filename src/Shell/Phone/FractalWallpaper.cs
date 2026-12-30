// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;
using Cosmos.Kernel.System.Graphics;
using GlieseOS.Fractals;

namespace GlieseOS.Shell.Phone;

/// <summary>
/// The fractals behind the home screen, one after another, all over it. They are worked out at
/// half the screen's width and height, and each of their pixels covers four of the screen's: a
/// phone has seven times the pixels of a watch's dial, and a figure would take that much longer.
/// </summary>
internal sealed class FractalWallpaper
{
    /// <summary>How many pixels of the screen one of a figure covers, across and down.</summary>
    private const int Scale = 2;

    /// <summary>The width of a figure.</summary>
    private readonly int _columns;

    private readonly FractalShow _show;

    /// <summary>A row of the screen.</summary>
    private readonly int[] _row;

    public FractalWallpaper(int width, int height)
    {
        _row = new int[width];
        _columns = (width + Scale - 1) / Scale;
        _show = new FractalShow(new FractalPlot(_columns, (height + Scale - 1) / Scale));
    }

    /// <summary>Whether the figure is late: the next pass is wanted at once.</summary>
    public bool IsLate => _show.IsLate;

    /// <summary>Goes on with the figure. Call it once a pass, while it is shown.</summary>
    /// <returns>True when a frame has to be drawn.</returns>
    public bool Step()
    {
        return _show.Step();
    }

    /// <summary>Covers a canvas of the size the wallpaper was made for. The figures are opaque: nothing is blended.</summary>
    public void Draw(Canvas target)
    {
        int[] figure = _show.Pixels;
        for (int y = 0; y < target.Height; y++)
        {
            if (y % Scale == 0)
            {
                ReadOnlySpan<int> from = figure.AsSpan(y / Scale * _columns, _columns);
                for (int x = 0; x < _row.Length; x++)
                {
                    _row[x] = from[x / Scale];
                }
            }

            target.DrawArray(_row, 0, y, _row.Length, 1);
        }
    }
}
