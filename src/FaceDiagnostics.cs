using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using Cosmos.Kernel.HAL.DriverKit;
using Cosmos.Kernel.System.Graphics;
using GlieseOS.Drivers.Machine;
using GlieseOS.Ui;

namespace GlieseOS;

/// <summary>
/// What some of the watch's drivers found, written over the face: the watch has no serial
/// port, so a build made to try drivers says it on the panel. Above the time, the first
/// device that has no driver and why, or that all have one. Under it, a few lines that each
/// kind of diagnostics fills, written again twice a second.
/// </summary>
internal abstract class FaceDiagnostics
{
    /// <summary>The lines under the time, and how long a page of them stays when there are several.</summary>
    protected const int LinesUnder = 5;
    protected const long PageMilliseconds = 3000;

    /// <summary>How often the lines are written again.</summary>
    private const long PeriodMilliseconds = 500;

    /// <summary>The lines above the time, and where each block starts, in parts of 100 of the panel.</summary>
    private const int LinesAbove = 4;
    private const int AboveStartsAt = 11;
    private const int UnderStartsAt = 63;

    /// <summary>How far from the dial's edge a line stays.</summary>
    private const int Margin = 22;

    private static readonly TextStyle s_style = new(19, 21, 16);

    private static readonly Color s_color = Color.White;

    private readonly int _left;
    private readonly int _top;
    private readonly int _panel;

    private long _last;

    /// <param name="left">Where the panel is on the screen.</param>
    /// <param name="panel">The panel's width and height.</param>
    protected FaceDiagnostics(int left, int top, int panel)
    {
        _left = left;
        _top = top;
        _panel = panel;
    }

    /// <summary>The height of a line.</summary>
    protected static int LineHeight => s_style.LineHeight;

    /// <summary>The time since the kernel started, in milliseconds.</summary>
    protected static long Milliseconds => Stopwatch.GetTimestamp() / Math.Max(1, Stopwatch.Frequency / 1000);

    /// <summary>Where the first line under the time is.</summary>
    protected int Under => _top + (_panel * UnderStartsAt / 100);

    /// <summary>Whether the lines are due to be written again. Call it once a pass.</summary>
    public bool Changed()
    {
        long now = Stopwatch.GetTimestamp();
        if (now - _last < PeriodMilliseconds * Stopwatch.Frequency / 1000)
        {
            return false;
        }

        _last = now;
        return true;
    }

    /// <summary>Writes what the drivers found over the frame. Call it once the frame is composed.</summary>
    public abstract void Draw(Canvas screen);

    /// <summary>Writes, above the time, the first device beneath the machine that has no driver and why; else that all have one.</summary>
    /// <param name="first">The starts of the paths of the devices these diagnostics are about: one of them with no driver is named before any other.</param>
    protected void DrawDevices(Canvas screen, params string[] first)
    {
        DrawAbove(screen, Devices(first));
    }

    /// <summary>Writes a text above the time, on as many of the lines there as it takes.</summary>
    protected void DrawAbove(Canvas screen, string text)
    {
        int above = _top + (_panel * AboveStartsAt / 100);
        List<string> lines = WatchText.Wrap(text, s_style, WidthAt(above), LinesAbove);
        for (int i = 0; i < lines.Count; i++)
        {
            DrawLine(screen, lines[i], above + (i * s_style.LineHeight));
        }
    }

    /// <summary>Cuts a text at its spaces into lines the dial has room for under the time.</summary>
    /// <param name="line">The line under the time, 0 for the first, whose room every line is cut to.</param>
    /// <param name="maxLines">No more lines than this are made: what is left is dropped.</param>
    protected List<string> WrapUnder(string text, int line, int maxLines)
    {
        return WatchText.Wrap(text, s_style, WidthAt(Under + (line * s_style.LineHeight)), maxLines);
    }

    /// <summary>Writes a line in the middle of the dial, cut to the width the dial has there.</summary>
    protected void DrawLine(Canvas screen, string text, int y)
    {
        string fitted = WatchText.Fit(text, s_style, WidthAt(y));
        int x = _left + ((_panel - WatchText.Measure(fitted, s_style)) / 2);
        WatchText.Draw(screen, fitted, s_style, s_color, x, y);
    }

    /// <summary>The state a driver left on its node, the first of that kind beneath the machine; null when none did.</summary>
    protected static T? StateOf<T>()
        where T : class
    {
        DeviceNode? root = MachineDevices.Root;
        return root is null ? null : StateOf<T>(root);
    }

    private static T? StateOf<T>(DeviceNode node)
        where T : class
    {
        if (node.Binding?.DriverState is T state)
        {
            return state;
        }

        for (int i = 0; i < node.Children.Count; i++)
        {
            T? found = StateOf<T>(node.Children[i]);
            if (found is not null)
            {
                return found;
            }
        }

        return null;
    }

    private static string Devices(string[] first)
    {
        List<string> lines = MachineDevices.Describe();
        string? other = null;
        for (int i = 0; i < lines.Count; i++)
        {
            if (lines[i].EndsWith(nameof(NodeState.Bound), StringComparison.Ordinal))
            {
                continue;
            }

            for (int j = 0; j < first.Length; j++)
            {
                if (lines[i].StartsWith(first[j], StringComparison.Ordinal))
                {
                    return lines[i];
                }
            }

            other ??= lines[i];
        }

        return other ?? $"{lines.Count} devices bound";
    }

    /// <summary>The width the dial leaves a line whose top is at <paramref name="y"/>.</summary>
    private int WidthAt(int y)
    {
        int radius = _panel / 2;
        int top = Math.Abs(y - _top - radius);
        int bottom = Math.Abs(y + s_style.LineHeight - _top - radius);
        int offset = Math.Max(top, bottom);
        if (offset >= radius)
        {
            return 0;
        }

        int half = (int)Math.Sqrt((radius * radius) - (offset * offset));
        return Math.Max(0, (2 * half) - (2 * Margin));
    }
}
