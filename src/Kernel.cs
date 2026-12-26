using System;
using System.Diagnostics;
using Aura.UI;
using Cosmos.Kernel.System.Diagnostics;
using Cosmos.Kernel.System.Graphics;
using Cosmos.Kernel.System.Input;
using GlieseOS.Drivers.Machine;
using GlieseOS.Drivers.Touch;
using Sys = Cosmos.Kernel.System;

namespace GlieseOS;

/// <summary>
/// The GlieseOS kernel. Takes the watch's panel, starts the UI kit on it and shows the watch's
/// shell, its face first: a pass reads the time and the pointer, and a frame is drawn when
/// what is shown changed or the pointer did.
/// <para>
/// The pointer is the finger on the watch, whose touchscreen has drivers of its own on
/// Cosmos's driver kit (src/Drivers), and a mouse on a machine that has one. The watch's WiFi
/// chip has drivers there too, which join the network the build names; a thread then asks
/// for an address on it (<see cref="WatchNetwork"/>).
/// </para>
/// </summary>
public class Kernel : Sys.Kernel
{
    /// <summary>The smallest and the largest line of text the kit's font can have.</summary>
    private const int MinLineHeight = 8;
    private const int MaxLineHeight = 255;

    /// <summary>
    /// The width and the height of the panel shown on a screen that is not square, which is
    /// not the watch's: the 41 mm Pixel Watch 3's.
    /// </summary>
    private const int VirtualPanel = 408;

    private Canvas? _canvas;
    private WatchShell? _shell;

    /// <summary>The mouse that stands in for the finger, null in a kernel built without mouse support.</summary>
    private TouchPointer? _pointer;

    /// <summary>The frames drawn since the minute changed, and the time they took, for the log.</summary>
    private int _frames;
    private long _frameTicks;

#if TOUCH_DIAGNOSTICS || WIFI_DIAGNOSTICS
    /// <summary>What the drivers being tried found, written over the face in a build made to try them.</summary>
    private FaceDiagnostics? _diagnostics;
#endif

    public Kernel()
    {
        // The machine's devices are published before Cosmos starts the drivers, so that what
        // their drivers say shows on the panel, where the kernel's log still is at that point.
        try
        {
            MachineDevices.Publish();
        }
        catch (Exception ex)
        {
            ReportFailure("devices", ex);
        }
    }

    protected override void BeforeRun()
    {
        try
        {
            Canvas canvas = Canvas.GetFullScreen();

            // The watch's panel is square, and the dial is the circle it holds. A screen that is
            // not square is a virtual machine's: the shell shows the watch's panel in its middle.
            int panel = canvas.Width == canvas.Height
                ? canvas.Width
                : Math.Min(VirtualPanel, Math.Min(canvas.Width, canvas.Height));
            int lineHeight = Math.Clamp(panel / WatchFace.LinesPerDial, MinLineHeight, MaxLineHeight);

            // The kit's components are created once it has started.
            Gui.Initialize(canvas, WatchFont.Load(lineHeight));
            _shell = new WatchShell(canvas.Width, canvas.Height, panel);
            _canvas = canvas;

            // CosmosEnableMouse in the project says whether the kernel reads a pointer: the
            // watch's touchscreen, or a mouse. The touchscreen covers the panel.
            _pointer = MouseManager.IsEnabled ? new TouchPointer(canvas.Width, canvas.Height) : null;
            PointerPlacement.UsePanel((canvas.Width - panel) / 2, (canvas.Height - panel) / 2, panel, panel);
#if TOUCH_DIAGNOSTICS
            _diagnostics = new TouchDiagnostics((canvas.Width - panel) / 2, (canvas.Height - panel) / 2, panel);
#elif WIFI_DIAGNOSTICS
            _diagnostics = new WifiDiagnostics((canvas.Width - panel) / 2, (canvas.Height - panel) / 2, panel);
#endif
#if WIFI_BENCH
            Drivers.Bench.WifiBenchDriver.Report();
#endif
            WatchNetwork.Start();

            Log.WriteString("[GlieseOS] panel ");
            Log.WriteNumber(canvas.Width);
            Log.WriteString("x");
            Log.WriteNumber(canvas.Height);
            Log.WriteString(", the watch's ");
            Log.WriteNumber(panel);
            Log.WriteString("x");
            Log.WriteNumber(panel);
            Log.WriteString("\n");
        }
        catch (Exception ex)
        {
            // An exception that leaves BeforeRun is not caught by the base kernel.
            ReportFailure("start", ex);
        }
    }

    protected override void Run()
    {
        Canvas? canvas = _canvas;
        WatchShell? shell = _shell;
        TouchPointer? pointer = _pointer;
        if (canvas is null || shell is null)
        {
            Stop();
            return;
        }

        // The base kernel writes two serial lines around every Run() call, so the passes stay
        // inside one call. It ends when the kernel stops.
        try
        {
            while (!Stopped)
            {
                // A pass does not wait for the next one: Cosmos's wait halts the CPU until an
                // interrupt, and nothing says yet that the watch's timer raises one.
                bool pointerChanged = pointer is not null && pointer.Update();
                bool shellChanged = shell.Update(DateTime.Now);
#if TOUCH_DIAGNOSTICS || WIFI_DIAGNOSTICS
                pointerChanged |= _diagnostics is not null && shell.ShowsFace && _diagnostics.Changed();
#endif
                if (!shellChanged && !pointerChanged)
                {
                    continue;
                }

                // Composing the frame puts what is shown back over the whole screen, so the
                // mark of the frame before is gone: the pointer is marked on top of it, last.
                long started = Stopwatch.GetTimestamp();
                Gui.Windows.DrawWindows();
#if TOUCH_DIAGNOSTICS || WIFI_DIAGNOSTICS
                if (shell.ShowsFace)
                {
                    _diagnostics?.Draw(canvas);
                }
#endif
                pointer?.Draw(canvas);
                canvas.Display();
                _frames++;
                _frameTicks += Stopwatch.GetTimestamp() - started;

                if (!shell.MinuteChanged)
                {
                    continue;
                }

                Log.WriteString("[GlieseOS] face ");
                Log.WriteString(shell.Time);
                Log.WriteString("\n");
                WriteFrames();

                // A frame leaves garbage (the time's text, a line cut to its row), and the
                // collector otherwise runs only once memory is out: collect when the time
                // changed, which is once a minute, and not at each frame.
                long before = Stopwatch.GetTimestamp();
                MemoryDiagnostics.Collect();
                Log.WriteString("[GlieseOS] collected in ");
                Log.WriteNumber((int)((Stopwatch.GetTimestamp() - before) * 1000 / Stopwatch.Frequency));
                Log.WriteString(" ms\n");
            }
        }
        catch (Exception ex)
        {
            ReportFailure("frame", ex);
            Stop();
        }
    }

    /// <summary>Writes how many frames the minute that ended had, and how long one took to draw and show.</summary>
    private void WriteFrames()
    {
        Log.WriteString("[GlieseOS] frames ");
        Log.WriteNumber(_frames);
        Log.WriteString(", ");
        Log.WriteNumber(_frames == 0 ? 0 : (int)(_frameTicks * 1000000 / Stopwatch.Frequency / _frames));
        Log.WriteString(" us each\n");
        _frames = 0;
        _frameTicks = 0;
    }

    private static void ReportFailure(string stage, Exception ex)
    {
        Log.WriteString("[GlieseOS] ");
        Log.WriteString(stage);
        Log.WriteString(" failed: ");
        Log.WriteString(ex.Message);
        Log.WriteString("\n");
    }
}
