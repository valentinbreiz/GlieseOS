using System;
using System.Diagnostics;
using Aura.UI;
using Cosmos.Kernel.System.Diagnostics;
using Cosmos.Kernel.System.Graphics;
using Cosmos.Kernel.System.Input;
using GlieseOS.Drivers.Touch;
using GlieseOS.Network;
using GlieseOS.Settings;
using GlieseOS.Storage;
using GlieseOS.Timekeeping;

namespace GlieseOS.Shell.Watch;

/// <summary>What the kernel's loop calls of the watch's shell: how it starts, its passes and its frames.</summary>
internal sealed partial class WatchShell
{
    /// <summary>The smallest and the largest line of text the kit's font can have.</summary>
    private const int MinLineHeight = 8;
    private const int MaxLineHeight = 255;

    /// <summary>
    /// The width and the height of the panel shown on a screen that is not square, which is
    /// not the watch's: the 41 mm Pixel Watch 3's.
    /// </summary>
    private const int VirtualPanel = 408;

    /// <summary>How often the garbage is collected, in milliseconds: often while a module runs, which leaves some at each call.</summary>
    private const long ModuleCollectPeriod = 5000;
    private const long RestCollectPeriod = 60000;

    /// <summary>The finger, or the mouse that stands in for it. Null in a kernel built without mouse support.</summary>
    private TouchPointer? _pointer;

    /// <summary>The frames drawn since the minute changed, and the time they took, for the log.</summary>
    private int _frames;
    private long _frameTicks;

    /// <summary>
    /// None: Cosmos's wait halts the CPU until an interrupt, and nothing says yet that the
    /// watch's timer raises one.
    /// </summary>
    public uint IdleWait => 0;

    /// <summary>Never under a finger, which would feel it.</summary>
    public long CollectPeriod => Gui.Pointer.IsLeftButtonDown ? long.MaxValue : RunsModule ? ModuleCollectPeriod : RestCollectPeriod;

    /// <summary>Starts the kit on the watch's panel, the shell on the kit, and the watch's network.</summary>
    public static WatchShell Start(Canvas canvas, IFileStore storage, SystemSettings settings)
    {
        // The watch's panel is square, and the dial is the circle it holds. A screen that is
        // not square is a virtual machine's: the shell shows the watch's panel in its middle.
        int panel = canvas.Width == canvas.Height
            ? canvas.Width
            : Math.Min(VirtualPanel, Math.Min(canvas.Width, canvas.Height));
        int lineHeight = Math.Clamp(panel / WatchFace.LinesPerDial, MinLineHeight, MaxLineHeight);

        // The kit's components are created once it has started.
        Gui.Initialize(canvas, WatchFont.Load(lineHeight));
        WatchShell shell = new(canvas, panel, storage, settings)
        {
            // CosmosEnableMouse in the project says whether the kernel reads a pointer: the
            // watch's touchscreen, or a mouse. The touchscreen covers the panel.
            _pointer = MouseManager.IsEnabled ? new TouchPointer(canvas.Width, canvas.Height) : null
        };
        PointerPlacement.UsePanel((canvas.Width - panel) / 2, (canvas.Height - panel) / 2, panel, panel);

        // The settings the storage kept, once the skin they paint is there.
        WatchSettings.Use(settings);
#if WIFI_BENCH
        Drivers.Bench.WifiBenchDriver.Report();
#endif
#if NETWORK_DIAGNOSTICS
        Diagnostics.DiagnosticsServer.Start();
#endif
        WatchNetwork.Start();
        return shell;
    }

    public bool Update()
    {
        bool pointerChanged = _pointer is not null && _pointer.Update();
        return Step(SystemClock.Now) || pointerChanged;
    }

    public void Draw()
    {
        // Composing the frame puts what is shown back over the whole screen, so the mark of the
        // frame before is gone: the pointer is marked on top of it, last.
        long started = Stopwatch.GetTimestamp();
        Gui.Windows.DrawWindows();
        _pointer?.Draw(_canvas);
        _canvas.Display();
        _frames++;
        _frameTicks += Stopwatch.GetTimestamp() - started;
        if (MinuteChanged)
        {
            WriteMinute();
        }
    }

    public void EndPass(long busyTicks)
    {
        _system.Processes.EndPass(busyTicks);
    }

    /// <summary>Writes the time, how many frames the minute that ended had, and how long one took to draw and show.</summary>
    private void WriteMinute()
    {
        int microseconds = _frames == 0 ? 0 : (int)(_frameTicks * 1000000 / Stopwatch.Frequency / _frames);
        Log.WriteString($"[GlieseOS] face {Time}\n");
        Log.WriteString($"[GlieseOS] frames {_frames}, {microseconds} us each\n");
        FaceFigures.SetFrames(_frames, microseconds);
        _frames = 0;
        _frameTicks = 0;
    }
}
