using System;
using Aura.UI;
using Cosmos.Kernel.System.Diagnostics;
using Cosmos.Kernel.System.Graphics;
using Cosmos.Kernel.System.Input;
using Sys = Cosmos.Kernel.System;

namespace GlieseOS;

/// <summary>
/// The GlieseOS kernel. Takes the watch's panel, starts the UI kit on it and shows the watch
/// face: a pass reads the time and the pointer, and a frame is drawn when the face changed or
/// the pointer did.
/// </summary>
public class Kernel : Sys.Kernel
{
    /// <summary>The smallest and the largest line of text the kit's font can have.</summary>
    private const int MinLineHeight = 8;
    private const int MaxLineHeight = 255;

    private Canvas? _canvas;
    private WatchFace? _face;

    /// <summary>The mouse that stands in for the finger, null in a kernel built without mouse support.</summary>
    private TouchPointer? _pointer;

    protected override void BeforeRun()
    {
        try
        {
            Canvas canvas = Canvas.GetFullScreen();

            // The dial is the largest circle the panel holds, and the text is sized from it.
            int diameter = Math.Min(canvas.Width, canvas.Height);
            int lineHeight = Math.Clamp(diameter / WatchFace.LinesPerDial, MinLineHeight, MaxLineHeight);

            // The kit's components are created once it has started.
            Gui.Initialize(canvas, WatchFont.Load(lineHeight));
            _face = new WatchFace(canvas.Width, canvas.Height);
            _canvas = canvas;

            // CosmosEnableMouse in the project says whether the kernel reads a mouse.
            _pointer = MouseManager.IsEnabled ? new TouchPointer(canvas.Width, canvas.Height) : null;

            Log.WriteString("[GlieseOS] panel ");
            Log.WriteNumber(canvas.Width);
            Log.WriteString("x");
            Log.WriteNumber(canvas.Height);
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
        WatchFace? face = _face;
        TouchPointer? pointer = _pointer;
        if (canvas is null || face is null)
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
                bool timeChanged = face.Tick(DateTime.Now);
                bool pointerChanged = pointer is not null && pointer.Update();
                if (!face.RefreshDirty() && !pointerChanged)
                {
                    continue;
                }

                // Composing the frame puts the face back over the whole panel, so the mark of
                // the frame before is gone: the pointer is marked on top of it, last.
                Gui.Windows.DrawWindows();
                pointer?.Draw(canvas);
                canvas.Display();

                if (!timeChanged)
                {
                    continue;
                }

                Log.WriteString("[GlieseOS] face ");
                Log.WriteString(face.Time);
                Log.WriteString("\n");

                // A frame leaves garbage (the time's text, its glyphs), and the collector
                // otherwise runs only once memory is out: collect when the time changed, which
                // is once a minute, and not at each frame the pointer asks for.
                MemoryDiagnostics.Collect();
            }
        }
        catch (Exception ex)
        {
            ReportFailure("frame", ex);
            Stop();
        }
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
