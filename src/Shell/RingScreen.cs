using Aura.UI.Screens;
using GlieseOS.Apps;
using GlieseOS.Hardware;
using GlieseOS.Timekeeping;

namespace GlieseOS.Shell;

/// <summary>
/// What a device shows over everything else while an alarm or the timer rings. The kernel has
/// no driver for a speaker, so what rings is the panel, which goes from dark to the accent and
/// back, and the vibrator with it on a device that has one. It stays until it is answered.
/// </summary>
internal sealed class RingScreen
{
    private const string LayoutFile = "Ringing.xml";

    /// <summary>How long the panel is lit, then how long it is not, in milliseconds: one flash a second, slow enough for any eye.</summary>
    private const long HalfPeriod = 500;

    private readonly long _start = Timekeeper.Milliseconds;

    /// <summary>The flash the panel is in, counted from the first. The vibrator beats once in each.</summary>
    private long _flash = -1;

    public AppHost Host { get; }

    /// <summary>Whether it was answered.</summary>
    public bool IsOver { get; private set; }

    /// <param name="width">The width a component of the screen spans.</param>
    public RingScreen(Ring ring, int width)
    {
        Host = new AppHost("Ringing", width, LayoutFile, EmbeddedFiles.ReadText(LayoutFile));
        Host.On("stop", OnStop);
        Host.On("later", OnLater);

        ScreenElement what = Host.Find("what");
        ScreenElement note = Host.Find("note");
        if (ring.Alarm is Alarm alarm)
        {
            what.Text = ClockText.Digits(alarm.Minutes / 60, alarm.Minutes % 60, SystemClock.Counts24);
            string half = SystemClock.Counts24 ? string.Empty : $"{ClockText.Half(alarm.Minutes / 60)}, ";
            note.Text = $"{half}{alarm.DaysText()}";
            return;
        }

        Host.Screen.Title = "Timer";
        what.Text = "0:00";
        note.Text = $"{DurationText.InWords(ring.TimerLength / 1000)} are over";
        Host.Find("later").Text = "+1 min";
    }

    /// <summary>Lights the panel, or not, and has the vibrator beat as it lights. Call it once a pass.</summary>
    public void Pass()
    {
        long halves = (Timekeeper.Milliseconds - _start) / HalfPeriod;
        Host.Screen.IsLit = halves % 2 == 0;
        if (Host.Screen.IsLit && halves / 2 != _flash)
        {
            _flash = halves / 2;
            Vibrator.Ring();
        }
    }

    private void OnStop()
    {
        Vibrator.Stop();
        Timekeeper.Ringer.Stop();
        Host.Log("stopped");
        IsOver = true;
    }

    /// <summary>The alarm is put off, and the timer has a minute more. Back is that too: a gesture made by mistake stops no alarm.</summary>
    private void OnLater()
    {
        Vibrator.Stop();
        bool isTimer = Timekeeper.Ringer.Current?.Alarm is null;
        Timekeeper.Ringer.Snooze(Timekeeper.Milliseconds);
        if (isTimer)
        {
            Timekeeper.Timer.Start(60 * 1000, Timekeeper.Milliseconds);
        }

        Host.Log(isTimer ? "a minute more" : $"put off for {Ringer.SnoozeMinutes} min");
        IsOver = true;
    }
}
