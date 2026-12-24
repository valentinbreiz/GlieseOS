using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using Cosmos.Kernel.HAL.DriverKit;
using Cosmos.Kernel.System.Graphics;
using GlieseOS.Drivers;
using GlieseOS.Drivers.Machine;
using GlieseOS.Drivers.Qualcomm;
using GlieseOS.Drivers.Touch;
using GlieseOS.Ui;

namespace GlieseOS;

/// <summary>
/// What the touchscreen's drivers found, written over the face: the watch has no serial port,
/// so a build made to try the drivers (<c>-p:TouchDiagnostics=true</c>) says it on the panel.
/// Above the time, the first device that has no driver and why, or that all have one. Under
/// it, what the controller says of itself and what is read from it, twice a second. While
/// nothing reads from the controller, the stages its drivers named as they started take turns
/// with those figures, a few at a time.
/// </summary>
internal sealed class TouchDiagnostics
{
    /// <summary>How often the figures are written again.</summary>
    private const long PeriodMilliseconds = 500;

    /// <summary>The lines above the time and under it, and where each block starts, in parts of 100 of the panel.</summary>
    private const int LinesAbove = 4;
    private const int AboveStartsAt = 11;
    private const int UnderStartsAt = 63;

    /// <summary>The lines under the time, and how long each page of them stays.</summary>
    private const int LinesUnder = 5;
    private const long PageMilliseconds = 3000;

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
    public TouchDiagnostics(int left, int top, int panel)
    {
        _left = left;
        _top = top;
        _panel = panel;
    }

    /// <summary>Whether the figures are due to be written again. Call it once a pass.</summary>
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
    public void Draw(Canvas screen)
    {
        int above = _top + (_panel * AboveStartsAt / 100);
        int widthAbove = WidthAt(above);
        List<string> lines = WatchText.Wrap(Devices(), s_style, widthAbove, LinesAbove);
        for (int i = 0; i < lines.Count; i++)
        {
            DrawLine(screen, lines[i], above + (i * s_style.LineHeight));
        }

        int under = _top + (_panel * UnderStartsAt / 100);
        TouchScreen? touch = TouchScreen.Current;

        // While the touchscreen does not read, the stages of the start take turns with the
        // figures: a title and the next few stages a page.
        IReadOnlyList<string> trace = DriverTrace.Lines;
        int perPage = LinesUnder - 1;
        bool trouble = touch is null || touch.Reports == 0 || touch.Failures > 0;
        int tracePages = trouble ? (trace.Count + perPage - 1) / perPage : 0;
        long milliseconds = Stopwatch.GetTimestamp() / Math.Max(1, Stopwatch.Frequency / 1000);
        int page = (int)(milliseconds / PageMilliseconds % (1 + tracePages));
        if (page > 0)
        {
            DrawLine(screen, $"start {page}/{tracePages}", under);
            int first = (page - 1) * perPage;
            for (int i = first; i < trace.Count && i < first + perPage; i++)
            {
                under += s_style.LineHeight;
                DrawLine(screen, trace[i], under);
            }

            return;
        }

        if (touch is not null)
        {
            Nt38350 chip = touch.Chip;
            string pace = touch.PolledByKernel ? "loop" : "kit";
            DrawLine(screen, $"fw {chip.FirmwareVersion} {chip.MaxX}x{chip.MaxY} {pace}", under);
            under += s_style.LineHeight;
            string finger = touch.Down ? "down" : "up";
            DrawLine(screen, $"{finger} {touch.X},{touch.Y} {touch.LastStatus}", under);
            under += s_style.LineHeight;
            DrawLine(screen, $"read {touch.Reports} lost {touch.Failures}", under);
            under += s_style.LineHeight;
            DrawLine(screen, $"fn {touch.FunctionPages} {touch.LastFunction}/{touch.LastCode} rst {touch.Restarts}", under);
            under += s_style.LineHeight;
        }

        GeniI2cMaster? bus = Bus();
        if (bus is not null)
        {
            DrawLine(screen, $"bus {bus.Transfers} lost {bus.Failures} {bus.LastFault:X}", under);
        }
    }

    /// <summary>The first device beneath the machine that has no driver, and why; else that all have one.</summary>
    private static string Devices()
    {
        List<string> lines = MachineDevices.Describe();
        for (int i = 0; i < lines.Count; i++)
        {
            if (!lines[i].EndsWith(nameof(NodeState.Bound), StringComparison.Ordinal))
            {
                return lines[i];
            }
        }

        return $"{lines.Count} devices bound";
    }

    /// <summary>The I2C bus of the touch controller, once its driver has it.</summary>
    private static GeniI2cMaster? Bus()
    {
        DeviceNode? root = MachineDevices.Root;
        if (root is null || root.Children.Count == 0)
        {
            return null;
        }

        return root.Children[0].Binding?.DriverState as GeniI2cMaster;
    }

    /// <summary>Writes a line in the middle of the dial, cut to the width the dial has there.</summary>
    private void DrawLine(Canvas screen, string text, int y)
    {
        string fitted = WatchText.Fit(text, s_style, WidthAt(y));
        int x = _left + ((_panel - WatchText.Measure(fitted, s_style)) / 2);
        WatchText.Draw(screen, fitted, s_style, s_color, x, y);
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
