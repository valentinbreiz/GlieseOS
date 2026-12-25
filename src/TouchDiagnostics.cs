using System.Collections.Generic;
using Cosmos.Kernel.System.Graphics;
using GlieseOS.Drivers;
using GlieseOS.Drivers.Qualcomm;
using GlieseOS.Drivers.Touch;

namespace GlieseOS;

/// <summary>
/// What the touchscreen's drivers found, written over the face in a build made to try them
/// (<c>-p:TouchDiagnostics=true</c>). Under the time, what the controller says of itself and
/// what is read from it. While nothing reads from the controller, the stages its drivers
/// named as they started take turns with those figures, a few at a time.
/// </summary>
internal sealed class TouchDiagnostics : FaceDiagnostics
{
    /// <param name="left">Where the panel is on the screen.</param>
    /// <param name="panel">The panel's width and height.</param>
    public TouchDiagnostics(int left, int top, int panel)
        : base(left, top, panel)
    {
    }

    /// <inheritdoc/>
    public override void Draw(Canvas screen)
    {
        DrawDevices(screen);

        int under = Under;
        TouchScreen? touch = TouchScreen.Current;

        // While the touchscreen does not read, the stages of the start take turns with the
        // figures: a title and the next few stages a page.
        IReadOnlyList<string> trace = DriverTrace.Of(DriverTrace.Touch);
        int perPage = LinesUnder - 1;
        bool trouble = touch is null || touch.Reports == 0 || touch.Failures > 0;
        int tracePages = trouble ? (trace.Count + perPage - 1) / perPage : 0;
        int page = (int)(Milliseconds / PageMilliseconds % (1 + tracePages));
        if (page > 0)
        {
            DrawLine(screen, $"start {page}/{tracePages}", under);
            int first = (page - 1) * perPage;
            for (int i = first; i < trace.Count && i < first + perPage; i++)
            {
                under += LineHeight;
                DrawLine(screen, trace[i], under);
            }

            return;
        }

        if (touch is not null)
        {
            Nt38350 chip = touch.Chip;
            string pace = touch.PolledByKernel ? "loop" : "kit";
            DrawLine(screen, $"fw {chip.FirmwareVersion} {chip.MaxX}x{chip.MaxY} {pace}", under);
            under += LineHeight;
            string finger = touch.Down ? "down" : "up";
            DrawLine(screen, $"{finger} {touch.X},{touch.Y} {touch.LastStatus}", under);
            under += LineHeight;
            DrawLine(screen, $"read {touch.Reports} lost {touch.Failures}", under);
            under += LineHeight;
            DrawLine(screen, $"fn {touch.FunctionPages} {touch.LastFunction}/{touch.LastCode} rst {touch.Restarts}", under);
            under += LineHeight;
        }

        GeniI2cMaster? bus = StateOf<GeniI2cMaster>();
        if (bus is not null)
        {
            DrawLine(screen, $"bus {bus.Transfers} lost {bus.Failures} {bus.LastFault:X}", under);
        }
    }
}
