using System;
using System.Collections.Generic;
using System.Diagnostics;
using Cosmos.Kernel.System.Diagnostics;
using GlieseOS.Shell.Watch;

namespace GlieseOS.Fractals;

/// <summary>
/// The figures one after another, in an order taken at random, as the screensaver shows them:
/// each is drawn on black, stays whole for a while, and the next one comes.
/// <para>
/// The drawing is done in the kernel's own loop, a little at each pass (<see cref="Step"/>):
/// as much as the time asks for, so that a simple figure is seen being drawn, and no more
/// than <see cref="WorkMilliseconds"/>, so that the finger is still read in time. The
/// heaviest figures take longer than the time they are given.
/// </para>
/// </summary>
internal sealed class FractalShow
{
    /// <summary>How long a figure takes to be drawn, when the device can, and how long it stays.</summary>
    private const int DrawMilliseconds = 6000;
    private const int StayMilliseconds = 3000;

    /// <summary>The time between two frames, and the longest a pass works on a figure.</summary>
    private const int FrameMilliseconds = 50;
    private const int WorkMilliseconds = 8;

    private readonly Fractal[] _figures = FractalCatalog.CreateAll();
    private readonly FractalPlot _plot;
    private readonly Random _random = new((int)Stopwatch.GetTimestamp());

    /// <summary>The place of the figure shown among the figures.</summary>
    private int _index;

    /// <summary>What is left to draw of it, null once it is whole, and how far it is, from 0 to 1.</summary>
    private IEnumerator<float>? _drawing;
    private float _drawn;

    // In Stopwatch ticks: when the figure was started or became whole, the work it took, and the last frame.
    private long _since;
    private long _work;
    private long _frame;

    /// <summary>Whether something was drawn since the last frame.</summary>
    private bool _changed;

    /// <summary>Whether the last pass had more to draw than it had time for: the next one is then wanted at once.</summary>
    public bool IsLate { get; private set; }

    /// <summary>The picture as it is now, row after row.</summary>
    public int[] Pixels => _plot.Pixels;

    /// <param name="plot">What the figures are drawn on, which the show then keeps for itself.</param>
    public FractalShow(FractalPlot plot)
    {
        _plot = plot;
        _index = _figures.Length;
        Next();
    }

    /// <summary>Goes on with the figure. Call it once a pass, while it is shown.</summary>
    /// <returns>True when a frame has to be drawn.</returns>
    public bool Step()
    {
        long now = Stopwatch.GetTimestamp();
        double elapsed = Stopwatch.GetElapsedTime(_since, now).TotalMilliseconds;
        if (_drawing is null)
        {
            if (elapsed < StayMilliseconds)
            {
                return TakeFrame(now);
            }

            Next();
            elapsed = 0;
        }

        Draw(now, elapsed / DrawMilliseconds);
        return TakeFrame(now);
    }

    /// <summary>Draws the figure as far as it should be, or as far as a pass allows.</summary>
    /// <param name="due">How far it should be, from 0 to 1.</param>
    private void Draw(long start, double due)
    {
        IsLate = false;
        while (_drawing is not null && _drawn <= due)
        {
            _changed = true;
            if (_drawing.MoveNext())
            {
                _drawn = _drawing.Current;
            }
            else
            {
                _drawing = null;
            }

            if (Stopwatch.GetElapsedTime(start).TotalMilliseconds >= WorkMilliseconds)
            {
                IsLate = _drawing is not null && _drawn <= due;
                break;
            }
        }

        long now = Stopwatch.GetTimestamp();
        _work += now - start;
        if (_drawing is null)
        {
            Report((int)Stopwatch.GetElapsedTime(_since, now).TotalMilliseconds, (int)(_work * 1000 / Stopwatch.Frequency));
            _since = now;
        }
    }

    private bool TakeFrame(long now)
    {
        if (!_changed || Stopwatch.GetElapsedTime(_frame, now).TotalMilliseconds < FrameMilliseconds)
        {
            return false;
        }

        _changed = false;
        _frame = now;
        return true;
    }

    /// <summary>Starts the next figure on black. After the last one they come in another order.</summary>
    private void Next()
    {
        _index++;
        if (_index >= _figures.Length)
        {
            _index = 0;
            _random.Shuffle(_figures);
        }

        _plot.Clear();
        _drawing = _figures[_index].Draw(_plot, _random);
        _drawn = 0;
        _work = 0;
        _changed = true;
        _since = Stopwatch.GetTimestamp();
    }

    private void Report(int milliseconds, int workMilliseconds)
    {
        string name = _figures[_index].Name;
        Log.WriteString($"[GlieseOS] fractal {name}: {milliseconds} ms, {workMilliseconds} of work\n");
        FaceFigures.AddFractal(name, milliseconds, workMilliseconds);
    }
}
