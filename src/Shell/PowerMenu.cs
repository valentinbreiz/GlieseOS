using Aura.UI.Screens;
using GlieseOS.Apps;
using GlieseOS.Hardware;

namespace GlieseOS.Shell;

/// <summary>
/// What a device asks over everything else once its main button was held
/// (<see cref="MainButton"/>): to restart, to shut down, to restart into fastboot where the device
/// can, or nothing. A shell puts it on its panel, and the vibrator says it is there.
/// </summary>
internal sealed class PowerMenu
{
    private const string LayoutFile = "Power.xml";

    private readonly ScreenElement _dialog;

    public AppHost Host { get; }

    /// <summary>Whether it was left: a device that did what it was asked is not there to say so.</summary>
    public bool IsOver => !_dialog.Visible;

    /// <param name="width">The width a component of the screen spans.</param>
    public PowerMenu(int width)
    {
        Host = new AppHost("Power", width, LayoutFile, EmbeddedFiles.ReadText(LayoutFile));
        Host.On("restart", OnRestart);
        Host.On("shutDown", OnShutDown);
        Host.On("fastboot", OnFastboot);
        _dialog = Host.Find(MachinePower.HasFastboot ? "menuWithFastboot" : "menu");
        _dialog.Visible = true;
        Vibrator.Knock();
    }

    private void OnRestart()
    {
        Host.Log("restart");
        SayRefused(MachinePower.Restart());
    }

    private void OnShutDown()
    {
        Host.Log("shut down");
        SayRefused(MachinePower.ShutDown());
    }

    private void OnFastboot()
    {
        Host.Log("fastboot");
        string failure = MachinePower.RestartToFastboot();
        Host.Log(failure);
        Say($"Not restarted: {failure}.");
    }

    private void SayRefused(int answer)
    {
        Host.Log($"refused, {answer}");
        Say($"The firmware refused ({answer}).");
    }

    /// <summary>The device is still on: the menu stays, and says so.</summary>
    private void Say(string text)
    {
        _dialog.Text = text;
        _dialog.Visible = true;
    }
}
