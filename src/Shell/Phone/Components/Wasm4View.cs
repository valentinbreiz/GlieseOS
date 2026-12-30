// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;
using Aura.UI.Components;
using GlieseOS.Wasm4;

namespace GlieseOS.Shell.Phone.Components;

/// <summary>
/// The screen of a WASM-4 console on the panel: each pixel of the console is a square of
/// pixels of the panel. Black until a console is shown.
/// </summary>
internal sealed class Wasm4View : Component
{
    private const int Black = unchecked((int)0xFF000000);

    private readonly int _scale;
    private readonly int[] _screen = new int[Wasm4Console.ScreenSize * Wasm4Console.ScreenSize];

    /// <param name="scale">How many pixels of the panel a pixel of the console takes, each way.</param>
    public Wasm4View(int x, int y, int scale)
        : base(x, y, Wasm4Console.ScreenSize * scale, Wasm4Console.ScreenSize * scale)
    {
        _scale = scale;
        Array.Fill(_screen, Black);
    }

    /// <summary>Takes the console's screen as it is now, to show it at the next draw.</summary>
    public void Show(Wasm4Console console)
    {
        console.ReadScreen(_screen);
        MarkDirty();
    }

    /// <summary>Goes back to black, as before any console was shown.</summary>
    public void Blank()
    {
        Array.Fill(_screen, Black);
        MarkDirty();
    }

    /// <summary>The column of the console's screen under a column of the panel; off the screen when the view is not under it.</summary>
    public int ColumnAt(int panelX)
    {
        return Math.DivRem(panelX - AbsoluteX, _scale, out int rest) - (rest < 0 ? 1 : 0);
    }

    /// <summary>The row of the console's screen under a row of the panel.</summary>
    public int RowAt(int panelY)
    {
        return Math.DivRem(panelY - AbsoluteY, _scale, out int rest) - (rest < 0 ? 1 : 0);
    }

    public override void Draw()
    {
        int[] target = Pixels();
        int width = Width;

        for (int row = 0; row < Wasm4Console.ScreenSize; row++)
        {
            int source = row * Wasm4Console.ScreenSize;
            int first = row * _scale * width;

            // The first row of the squares, then that row again for the rest of their height.
            int index = first;
            for (int column = 0; column < Wasm4Console.ScreenSize; column++)
            {
                int color = _screen[source + column];
                for (int i = 0; i < _scale; i++)
                {
                    target[index++] = color;
                }
            }

            for (int repeat = 1; repeat < _scale; repeat++)
            {
                Array.Copy(target, first, target, first + (repeat * width), width);
            }
        }
    }

    /// <summary>The view is opaque: its rows are copied over the parent's, where the kit would blend each pixel.</summary>
    public override void Draw(Component component)
    {
        Draw();
        component.GetBuffer().DrawArray(Pixels(), X, Y, Width, Height);
    }

    private int[] Pixels()
    {
        return GetBuffer().GetBuffer() ?? throw new InvalidOperationException("The view has no buffer.");
    }
}
