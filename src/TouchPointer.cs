using System;
using System.Drawing;
using Aura.UI;
using Cosmos.Kernel.System.Diagnostics;
using Cosmos.Kernel.System.Graphics;
using Cosmos.Kernel.System.Input;
using GlieseOS.Drivers.Touch;

namespace GlieseOS;

/// <summary>
/// The pointer: the finger on the watch, whose touchscreen Cosmos takes as a pointer, and a
/// mouse that stands in for it on a machine with no touchscreen, the virtual machine for one.
/// A ring marks where it is, thicker while it presses. A ring and not a disc, so what is
/// under the finger stays visible.
/// <para>
/// A mouse's mark shows from the first time it moves or presses, and stays. A finger's shows
/// while it touches, and nothing is drawn over the face once it has lifted.
/// </para>
/// </summary>
internal sealed class TouchPointer
{
    /// <summary>The mark's radius is one part in that many of the dial.</summary>
    private const int RadiusPerDial = 24;

    private const int MinRadius = 8;

    /// <summary>The ring is one part in that many of its radius thick, at rest and while it presses.</summary>
    private const int ThicknessPerRadius = 8;
    private const int PressedThicknessPerRadius = 3;

    private const int MinThickness = 2;

    private static readonly Color s_color = Color.White;

    private readonly int _radius;

    private int _x;
    private int _y;
    private bool _pressed;

    /// <summary>Whether the pointer moved or pressed since the kernel started.</summary>
    private bool _seen;

    public TouchPointer(int width, int height)
    {
        // The pointer moves over the panel, nowhere else, and starts in its middle.
        MouseManager.SetScreenSize(width, height);
        MouseManager.SetPosition(width / 2, height / 2);

        _x = width / 2;
        _y = height / 2;
        _radius = Math.Max(MinRadius, Math.Min(width, height) / RadiusPerDial);
    }

    /// <summary>Reads the pointer, and gives the kit's components its clicks. Call it once a pass.</summary>
    /// <returns>True when the pointer moved, pressed or lifted since the last call.</returns>
    public bool Update()
    {
        // A kernel that gets no timer interrupt has no thread to read the touchscreen from:
        // its reports are then read here, in the kernel's loop.
        TouchScreen? touch = TouchScreen.Current;
        if (touch is not null && touch.PolledByKernel)
        {
            touch.PollIfDue();
        }

        PointerManager pointer = Gui.Pointer;
        pointer.Update();

        if (pointer.X == _x && pointer.Y == _y && pointer.IsLeftButtonDown == _pressed)
        {
            return false;
        }

        if (pointer.IsLeftButtonDown && !_pressed)
        {
            Log.WriteString("[GlieseOS] press ");
            Log.WriteNumber(pointer.X);
            Log.WriteString(",");
            Log.WriteNumber(pointer.Y);
            Log.WriteString("\n");
        }

        _x = pointer.X;
        _y = pointer.Y;
        _pressed = pointer.IsLeftButtonDown;
        _seen = true;
        return true;
    }

    /// <summary>Marks the pointer on the screen. Call it once the frame is composed, before it is shown.</summary>
    public void Draw(Canvas screen)
    {
        if (!_seen || (!_pressed && TouchScreen.Current is not null))
        {
            return;
        }

        int thickness = Math.Max(MinThickness, _radius / (_pressed ? PressedThicknessPerRadius : ThicknessPerRadius));
        Shapes.DrawRing(screen, _x, _y, _radius, thickness, s_color);
    }
}
