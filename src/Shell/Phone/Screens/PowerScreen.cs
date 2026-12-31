// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

namespace GlieseOS.Shell.Phone.Screens;

/// <summary>The power menu (<see cref="PowerMenu"/>), a dialog over the screen that was shown, which comes back once it was left.</summary>
internal sealed class PowerScreen : Screen
{
    private readonly Screen _under;
    private readonly PowerMenu _menu;

    /// <summary>Whether it was left.</summary>
    public bool IsOver => _menu.IsOver;

    /// <param name="under">The screen that is shown.</param>
    public PowerScreen(PhoneShell shell, Screen under) : base(shell, "Power")
    {
        _under = under;
        _menu = new PowerMenu(ContentWidth);
        Show(_menu.Host.Screen);
    }

    /// <summary>The screen under it, as it was last drawn: the kit dims it behind the dialog.</summary>
    protected override void DrawBackground()
    {
        if (_under.GetBuffer().GetBuffer() is int[] picture)
        {
            GetBuffer().DrawArray(picture, 0, 0, Width, Height);
        }
    }
}
