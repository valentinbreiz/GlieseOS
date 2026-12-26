using System;
using System.Collections.Generic;

namespace GlieseOS.Fractals;

/// <summary>
/// An L-system: a text that grows by rules (<see cref="LSystemReader"/>) and says how a pen
/// goes (<see cref="LSystemPen"/>). The figure is drawn by many pens at once, each its part of
/// the text.
/// </summary>
internal sealed class LSystem : Fractal
{
    private const int LinesPerStep = 100;
    private const int Pens = 24;

    private readonly string _start;
    private readonly (char Letter, string Text)[] _rules;
    private readonly string _pen;
    private readonly int _iterations;
    private readonly double _angle;
    private readonly double _firstAngle;
    private readonly int _color;

    /// <param name="pen">The letters that move the pen.</param>
    /// <param name="angle">What a turn is, in degrees: a whole number of them makes 360.</param>
    /// <param name="firstAngle">Where the pen goes before any turn. 0 is to the right, and 90 down.</param>
    /// <param name="color">The lines' color, as 0xRRGGBB.</param>
    public LSystem(string name, string start, (char Letter, string Text)[] rules, string pen, int iterations, double angle, double firstAngle, int color) : base(name)
    {
        _start = start;
        _rules = rules;
        _pen = pen;
        _iterations = iterations;
        _angle = angle;
        _firstAngle = firstAngle;
        _color = color;
    }

    public override IEnumerator<float> Draw(FractalPlot plot, Random random)
    {
        LSystemPen first = new(new LSystemReader(_start, _rules, _iterations), _pen, _angle, _firstAngle);
        FractalExtent extent = new(plot);
        int lines = 0;
        extent.AddToBox(first.X, first.Y);
        while (first.TryMove())
        {
            extent.AddToBox(first.X, first.Y);
            lines++;
            if (lines % LinesPerStep == 0)
            {
                yield return 0f;
            }
        }

        // The same lines again: a pen is left where each part starts.
        LSystemPen[] pens = new LSystemPen[Pens];
        int placed = 0;
        first.Restart();
        extent.AddToCircle(first.X, first.Y);
        for (int line = 0; line < lines; line++)
        {
            while (placed < Pens && FirstLine(placed, lines) == line)
            {
                pens[placed] = new LSystemPen(first);
                placed++;
            }

            first.TryMove();
            extent.AddToCircle(first.X, first.Y);
            if (line % LinesPerStep == 0)
            {
                yield return 0f;
            }
        }

        // A line of each in turn. A part has one more than another at most.
        int drawn = 0;
        for (int turn = 0; drawn < lines; turn++)
        {
            for (int i = 0; i < Pens; i++)
            {
                LSystemPen pen = pens[i];
                if (FirstLine(i, lines) + turn >= FirstLine(i + 1, lines))
                {
                    continue;
                }

                pen.TryMove();
                if (pen.Draws)
                {
                    plot.Line(extent.X(pen.FromX), extent.Y(pen.FromY), extent.X(pen.X), extent.Y(pen.Y), _color);
                }

                drawn++;
                if (drawn % LinesPerStep == 0)
                {
                    yield return (float)drawn / lines;
                }
            }
        }
    }

    /// <summary>The line a pen starts with, of all those of the figure.</summary>
    private static int FirstLine(int pen, int lines)
    {
        return (int)((long)pen * lines / Pens);
    }
}
