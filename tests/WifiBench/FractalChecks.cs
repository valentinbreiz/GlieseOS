using System;
using System.Collections.Generic;
using System.Text;
using GlieseOS.Fractals;

namespace GlieseOS.Tests;

/// <summary>The fractals of the wallpaper: that each is drawn whole, a little at a time, all over the panel at once and where it shows it, on a watch and on a phone, and what an L-system's text is.</summary>
internal static class FractalChecks
{
    private const int Panel = 408;

    /// <summary>What a phone's figures are drawn on: half of its screen between the two bars.</summary>
    private const int PhoneWidth = 360;
    private const int PhoneHeight = 656;
    private const int Seed = 5;

    /// <summary>The fewest pixels a figure has: the smallest is Cantor's dust.</summary>
    private const int FewestPixels = 1000;

    /// <summary>What one step may do at most, as a part of the pixels, and what a drawing may leave to the collector, which runs once a minute.</summary>
    private const int FewestSteps = 100;
    private const long MostBytes = 64 * 1024;

    /// <summary>
    /// When a figure is that far, each quarter of the panel has that part of what it will have
    /// at least: one that is drawn from an edge to the other has nothing in the last quarters.
    /// </summary>
    private const float Early = 0.25f;
    private const double EarlyPart = 0.002;

    /// <summary>A quarter with less of the figure than that is not looked at.</summary>
    private const int FewestInQuarter = 100;

    /// <summary>No color is lighter than that, or the time is not read over it.</summary>
    private const int LightestPart = 127;

    /// <summary>A color whose strongest part is under that is not seen on black.</summary>
    private const int DarkPart = 12;

    public static void Run()
    {
        Check.Case("The fractals of a watch's face");
        Fractal[] figures = FractalCatalog.CreateAll();
        Check.Equal(64, figures.Length, "the screensaver's list is whole");
        for (int i = 0; i < figures.Length; i++)
        {
            Draws(figures[i], i, FractalPlot.Round(Panel));
        }

        Check.Case("The fractals of a phone's Start");
        for (int i = 0; i < figures.Length; i++)
        {
            Draws(figures[i], i, new FractalPlot(PhoneWidth, PhoneHeight));
        }

        Check.Case("What a plot shows");
        FractalPlot round = FractalPlot.Round(Panel);
        FractalPlot whole = new(PhoneWidth, PhoneHeight);
        Check.That(round.Holds(Panel / 2, 0) && !round.Holds(0, 0) && !round.Holds(Panel - 1, Panel - 1), "a round one not its corners");
        Check.That(whole.Holds(0, 0) && whole.Holds(PhoneWidth - 1, PhoneHeight - 1), "another one all of them");
        Check.That(!whole.Holds(-1, 0) && !whole.Holds(PhoneWidth, 0) && !whole.Holds(0, -1) && !whole.Holds(0, PhoneHeight), "and nothing past its edges");

        Check.Case("The text of an L-system");
        Reads("FX", [('X', "X+YF"), ('Y', "FX-Y")], 6);
        Reads("X+X", [('X', "[F+F[---X-Y]F]"), ('Y', "[F[---Y]+F-F]")], 5);
        Reads("F", [('F', "F+F-g"), ('g', "ggg")], 4);
        Reads("F-F", [('F', "")], 3);
        Reads("F+F", [], 0);

        Check.Case("The colors of a palette");
        Check.Equal(0x000000, ColorPalette.OrangeBlue.ColorAt(0), "its first color at 0");
        Check.Equal(0x7F2800, ColorPalette.OrangeBlue.ColorAt(0.1), "half of the next one halfway there");
        Check.Equal(0xFF5000, ColorPalette.OrangeBlue.ColorAt(0.2), "that one at its place");
        Check.That(ColorPalette.Rainbow.ColorAt(1) == 0xFF00FF && ColorPalette.Rainbow.ColorAt(7) == 0xFF00FF, "the last one at 1 and after");
        Check.That(ColorPalette.Rainbow.ColorAt(-1) == 0xFF00FF && ColorPalette.OrangeBlue.ColorAt(double.NaN) == 0, "the first one before 0, and for no number");

        Check.Case("What is drawn off the plot");
        FractalPlot plot = new(16, 16);
        plot.Put(-1, 3, 0xFFFFFF);
        plot.Put(16, 3, 0xFFFFFF);
        plot.Put(3, -1, 0xFFFFFF);
        plot.Put(3, 16, 0xFFFFFF);
        plot.Put(-0.5, 3.0, 0xFFFFFF);
        plot.Put(double.NaN, double.PositiveInfinity, 0xFFFFFF);
        Check.Equal(0, Lit(plot, 1, out _), "is left out");
        plot.Line(-5, 8, 20, 8, 0xFFFFFF);
        Check.Equal(16, Lit(plot, 0, out _), "a line that crosses it is drawn from edge to edge");
    }

    private static void Draws(Fractal figure, int index, FractalPlot plot)
    {
        if (figure is PlaneFractal)
        {
            // A pixel that is drawn is opaque, be it black.
            Array.Clear(plot.Pixels);
        }

        int[] early = [];
        IEnumerator<float> drawing = figure.Draw(plot, new Random(Seed));
        int steps = 0;
        float last = 0;
        bool forward = true;
        long before = GC.GetAllocatedBytesForCurrentThread();
        while (drawing.MoveNext())
        {
            forward &= drawing.Current >= last && drawing.Current <= 1;
            last = drawing.Current;
            steps++;
            if (early.Length == 0 && last >= Early)
            {
                long kept = GC.GetAllocatedBytesForCurrentThread();
                early = Quarters(plot);
                before += GC.GetAllocatedBytesForCurrentThread() - kept;
            }
        }

        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        int lit = Lit(plot, 0, out int outside);
        bool fills = figure is PlaneFractal;
        bool dark = true;
        foreach (int pixel in plot.Pixels)
        {
            dark &= (pixel & 0xFF) <= LightestPart && ((pixel >> 8) & 0xFF) <= LightestPart && ((pixel >> 16) & 0xFF) <= LightestPart;
        }

        string name = $"{index}, {figure.Name}";
        Check.That(lit >= FewestPixels && outside == 0, $"{name}: {lit} pixels, {outside} of them where there are none");
        Check.That(forward && last > 0.9f && steps >= FewestSteps / 2, $"{name}: {steps} steps, none back, the last at {last:0.00}");
        Check.That(dark && bytes <= MostBytes, $"{name}: no color too light, {bytes} bytes left behind");

        int[] whole = Quarters(plot);
        double least = 1;
        for (int i = 0; i < whole.Length; i++)
        {
            least = whole[i] < FewestInQuarter ? least : Math.Min(least, (double)early[i] / whole[i]);
        }

        Check.That(least >= EarlyPart, $"{name}: a quarter of the way, {least:0.0000} at least of each quarter of the panel");
        if (fills)
        {
            Check.That(IsFilled(plot), $"{name}: every pixel the plot shows is drawn, and no other");
        }
    }

    /// <summary>How many pixels are seen in each quarter of the panel.</summary>
    private static int[] Quarters(FractalPlot plot)
    {
        int[] seen = new int[4];
        for (int i = 0; i < plot.Pixels.Length; i++)
        {
            int rgb = plot.Pixels[i] & 0xFFFFFF;
            if (Math.Max(rgb >> 16, Math.Max((rgb >> 8) & 0xFF, rgb & 0xFF)) >= DarkPart)
            {
                seen[(i / plot.Width / (plot.Height / 2) * 2) + (i % plot.Width / (plot.Width / 2))]++;
            }
        }

        return seen;
    }

    private static bool IsFilled(FractalPlot plot)
    {
        for (int i = 0; i < plot.Pixels.Length; i++)
        {
            if (plot.Holds(i % plot.Width, i / plot.Width) != (plot.Pixels[i] != 0))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>How many pixels are not black, and how many of those the plot does not show, that margin aside.</summary>
    private static int Lit(FractalPlot plot, int margin, out int outside)
    {
        int lit = 0;
        outside = 0;
        double radius = plot.MiddleX + 1 + margin;
        bool round = !plot.Holds(0, 0);
        for (int i = 0; i < plot.Pixels.Length; i++)
        {
            if ((plot.Pixels[i] & 0xFFFFFF) == 0)
            {
                continue;
            }

            lit++;
            double across = (i % plot.Width) + 0.5 - plot.MiddleX;
            double down = (i / plot.Width) + 0.5 - plot.MiddleY;
            if (round && (across * across) + (down * down) > radius * radius)
            {
                outside++;
            }
        }

        return lit;
    }

    /// <summary>What the reader gives is the text written out in full, twice in a row.</summary>
    private static void Reads(string start, (char Letter, string Text)[] rules, int iterations)
    {
        string whole = start;
        for (int i = 0; i < iterations; i++)
        {
            StringBuilder next = new();
            foreach (char letter in whole)
            {
                int rule = Array.FindIndex(rules, candidate => candidate.Letter == letter);
                next.Append(rule < 0 ? letter.ToString() : rules[rule].Text);
            }

            whole = next.ToString();
        }

        LSystemReader reader = new(start, rules, iterations);
        string first = ReadAll(reader);
        reader.Restart();
        Check.That(first == whole && ReadAll(reader) == whole, $"'{start}' grown {iterations} times: {whole.Length} letters");
    }

    private static string ReadAll(LSystemReader reader)
    {
        StringBuilder read = new();
        while (reader.TryRead(out char letter))
        {
            read.Append(letter);
        }

        return read.ToString();
    }
}
