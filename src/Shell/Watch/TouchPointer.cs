using System;
using System.Drawing;
using Aura.UI;
using Aura.UI.Input;
using Cosmos.Kernel.System.Diagnostics;
using Cosmos.Kernel.System.Graphics;
using Cosmos.Kernel.System.Input;
using GlieseOS.Drivers.Touch;
using GlieseOS.Hardware;
using GlieseOS.Timekeeping;

namespace GlieseOS.Shell.Watch;

/// <summary>
/// The pointer: the finger on the watch, whose touchscreen Cosmos takes as a pointer, and a
/// mouse that stands in for it on a machine with no touchscreen, the virtual machine for one.
/// A ring marks where it is, thicker while it presses. A ring and not a disc, so what is
/// under the finger stays visible. The watch's crown is the pointer's wheel, and the mouse's
/// own stands in for it. Clicked, it presses the wheel, and held (<see cref="IsButtonHeld"/>) it
/// is the shell's.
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

    private readonly PointerMark _mark;
    private readonly MainButton _button = new();

    /// <summary>Whether the pointer moved or pressed since the kernel started.</summary>
    private bool _seen;

    /// <summary>True for the one pass in which the crown was pressed for long enough to be held.</summary>
    public bool IsButtonHeld => _button.IsHeld;

    public TouchPointer(int width, int height)
    {
        // The pointer moves over the panel, nowhere else, and starts in its middle.
        MouseManager.SetScreenSize(width, height);
        MouseManager.SetPosition(width / 2, height / 2);

        int radius = Math.Max(MinRadius, Math.Min(width, height) / RadiusPerDial);
        _mark = new PointerMark(
            width / 2,
            height / 2,
            radius,
            Math.Max(MinThickness, radius / ThicknessPerRadius),
            Math.Max(MinThickness, radius / PressedThicknessPerRadius),
            Color.White);
    }

    /// <summary>Reads the pointer and the crown, and gives the kit's components its clicks. Call it once a pass.</summary>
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

        // Cosmos counts the wheel until someone takes it. The mouse of a virtual machine counts
        // it up where MouseManager says down is.
        int wheel = Crown.Read() - (MouseManager.ScrollDelta * PointerManager.WheelNotch);
        MouseManager.ResetScrollDelta();

        _button.Update(Crown.IsPressed || MouseManager.MiddleButton, Timekeeper.Milliseconds);
        PointerManager pointer = Gui.Pointer;
        pointer.Update(MouseManager.X, MouseManager.Y, MouseManager.LeftButton, MouseManager.RightButton, wheel, _button.IsClicked);
        if (_button.IsClicked || _button.IsHeld)
        {
            Log.WriteString(_button.IsHeld ? "[GlieseOS] crown held\n" : "[GlieseOS] crown pressed\n");
        }

        bool pressed = _mark.IsPressed;
        if (!_mark.Follow())
        {
            return false;
        }

        if (_mark.IsPressed && !pressed)
        {
            Log.WriteString("[GlieseOS] press ");
            Log.WriteNumber(pointer.X);
            Log.WriteString(",");
            Log.WriteNumber(pointer.Y);
            Log.WriteString("\n");
        }

        _seen = true;
        return true;
    }

    /// <summary>Marks the pointer on the screen. Call it once the frame is composed, before it is shown.</summary>
    public void Draw(Canvas screen)
    {
        if (!_seen || (!_mark.IsPressed && TouchScreen.Current is not null))
        {
            return;
        }

        _mark.Draw(screen);
    }
}
