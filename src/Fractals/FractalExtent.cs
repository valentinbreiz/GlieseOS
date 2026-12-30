using System;

namespace GlieseOS.Fractals;

/// <summary>
/// How large a figure is, so that it fills the largest circle the plot holds: it is gone through once for the
/// middle of the box it is in (<see cref="AddToBox"/>), and once more for how far from there
/// it goes (<see cref="AddToCircle"/>). It is then drawn with <see cref="X"/> and <see cref="Y"/>.
/// </summary>
internal sealed class FractalExtent
{
    private readonly FractalPlot _plot;

    private double _left = double.MaxValue;
    private double _right = double.MinValue;
    private double _top = double.MaxValue;
    private double _bottom = double.MinValue;
    private double _farthest;

    private double MiddleX => (_left + _right) / 2;

    private double MiddleY => (_top + _bottom) / 2;

    /// <summary>How many pixels one unit of the figure is.</summary>
    private double Scale => _farthest > 0 ? _plot.Radius / Math.Sqrt(_farthest) : 1;

    public FractalExtent(FractalPlot plot)
    {
        _plot = plot;
    }

    public void AddToBox(double x, double y)
    {
        _left = Math.Min(_left, x);
        _right = Math.Max(_right, x);
        _top = Math.Min(_top, y);
        _bottom = Math.Max(_bottom, y);
    }

    /// <summary>Call it once the box holds the whole figure.</summary>
    public void AddToCircle(double x, double y)
    {
        double across = x - MiddleX;
        double down = y - MiddleY;
        _farthest = Math.Max(_farthest, (across * across) + (down * down));
    }

    /// <summary>Where a point of the figure is on the plot.</summary>
    public double X(double x)
    {
        return _plot.MiddleX + ((x - MiddleX) * Scale);
    }

    public double Y(double y)
    {
        return _plot.MiddleY + ((y - MiddleY) * Scale);
    }
}
