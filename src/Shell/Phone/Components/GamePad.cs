// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System.Diagnostics;
using Aura.UI.Components;
using Aura.UI.Input;
using Aura.UI.Touch;
using Cosmos.Kernel.System.Input;
using GlieseOS.Apps;

namespace GlieseOS.Shell.Phone.Components;

/// <summary>
/// A gamepad for a finger: the four directions in a cross on the left, two action buttons on
/// the right, named by the layout. An app reads which are held; nothing is raised. The same
/// buttons are on a keyboard: the arrows, X or the space bar for the first action button, Z
/// or C for the second.
/// </summary>
internal sealed class GamePad : Container
{
    /// <summary>The height of a gamepad: its cross.</summary>
    public const int PadHeight = DirectionSize * 3;

    /// <summary>The most characters the name of an action button has: what fits on it.</summary>
    public const int MaxActionNameLength = 4;

    private const int DirectionSize = 96;
    private const int ActionSize = 128;
    private const int ActionGap = 24;

    /// <summary>
    /// How long a key pressed holds its button. The kernel's keyboard reports a key going
    /// down and not its release, so a press counts for a moment, which a key held renews
    /// each time it repeats.
    /// </summary>
    private const int KeyHoldMilliseconds = 130;

    private static readonly (Key Key, PadButtons Button)[] s_keys =
    [
        (Key.LeftArrow, PadButtons.Left),
        (Key.RightArrow, PadButtons.Right),
        (Key.UpArrow, PadButtons.Up),
        (Key.DownArrow, PadButtons.Down),
        (Key.X, PadButtons.A),
        (Key.Spacebar, PadButtons.A),
        (Key.Z, PadButtons.B),
        (Key.C, PadButtons.B)
    ];

    private readonly (GamePadButton Component, PadButtons Button)[] _buttons;

    /// <summary>For each key of <see cref="s_keys"/>, until when it holds its button, in Stopwatch ticks.</summary>
    private readonly long[] _keyHeldUntil = new long[s_keys.Length];

    /// <summary>The buttons held now: those under the finger, and those a key holds for a moment more.</summary>
    public PadButtons Held
    {
        get
        {
            PadButtons held = PadButtons.None;
            foreach ((GamePadButton Component, PadButtons Button) button in _buttons)
            {
                if (button.Component.Held)
                {
                    held |= button.Button;
                }
            }

            long now = Stopwatch.GetTimestamp();
            for (int i = 0; i < s_keys.Length; i++)
            {
                if (now < _keyHeldUntil[i])
                {
                    held |= s_keys[i].Button;
                }
            }

            return held;
        }
    }

    /// <param name="width">The width of the gamepad: the cross is against its left side, the action buttons against its right.</param>
    /// <param name="first">What the first action button says.</param>
    /// <param name="second">What the second action button says.</param>
    public GamePad(int width, string first, string second) : base(0, 0, width, PadHeight)
    {
        // The first the outer and upper one of the two, as a right thumb finds them.
        _buttons =
        [
            (new GamePadButton("^", DirectionSize, 0, DirectionSize, DirectionSize), PadButtons.Up),
            (new GamePadButton("<", 0, DirectionSize, DirectionSize, DirectionSize), PadButtons.Left),
            (new GamePadButton(">", DirectionSize * 2, DirectionSize, DirectionSize, DirectionSize), PadButtons.Right),
            (new GamePadButton("v", DirectionSize, DirectionSize * 2, DirectionSize, DirectionSize), PadButtons.Down),
            (new GamePadButton(first, width - ActionSize, PadHeight - ActionSize - ActionGap, ActionSize, ActionSize), PadButtons.A),
            (new GamePadButton(second, width - (ActionSize * 2) - ActionGap, PadHeight - ActionSize, ActionSize, ActionSize), PadButtons.B)
        ];

        foreach ((GamePadButton Component, PadButtons Button) button in _buttons)
        {
            AddChild(button.Component);
        }
    }

    /// <summary>
    /// Takes the gamepad's keys from the keyboard. Escape never gets here: the shell's filter
    /// takes it first, for Back. Any other key is dropped, as the shell drops what a screen
    /// did not read.
    /// </summary>
    public override void Update()
    {
        base.Update();

        while (KeyboardInput.TryGetKey(out KeyEvent key))
        {
            for (int i = 0; i < s_keys.Length; i++)
            {
                if (key.Key == s_keys[i].Key)
                {
                    _keyHeldUntil[i] = Stopwatch.GetTimestamp() + (Stopwatch.Frequency * KeyHoldMilliseconds / 1000);
                }
            }
        }
    }
}
