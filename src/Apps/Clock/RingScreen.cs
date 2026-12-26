using GlieseOS.Layout;
using GlieseOS.Timekeeping;

namespace GlieseOS.Apps.Clock;

/// <summary>
/// What the watch shows over everything else while an alarm or the timer rings. The kernel has
/// no driver for the watch's speaker nor for its vibrator, so what rings is the panel: the whole
/// of it goes from black to the accent and back. It stays until it is answered.
/// </summary>
internal sealed class RingScreen
{
    private const string LayoutFile = "Apps/Clock/Ringing.xml";

    /// <summary>How long the panel is lit, then how long it is not, in milliseconds: one flash a second, slow enough for any eye.</summary>
    private const long HalfPeriod = 500;

    private readonly long _start = Timekeeper.Milliseconds;

    public AppHost Host { get; }

    /// <summary>Whether it was answered.</summary>
    public bool IsOver { get; private set; }

    public RingScreen(Ring ring, int panel)
    {
        Host = new AppHost("Ringing", panel);
        WatchLayout.Build("Ringing.xml", WatchResources.ReadText(LayoutFile), Host);
        Host.On("stop", OnStop);
        Host.On("later", OnLater);

        WatchElement what = Host.Find("what");
        WatchElement note = Host.Find("note");
        if (ring.Alarm is Alarm alarm)
        {
            Host.SetScreen("Alarm", "later");
            what.SetText(ClockText.Digits(alarm.Minutes / 60, alarm.Minutes % 60, WatchSettings.Clock24));
            string half = WatchSettings.Clock24 ? string.Empty : $"{ClockText.Half(alarm.Minutes / 60)}, ";
            note.SetText($"{half}{alarm.DaysText()}");
            return;
        }

        Host.SetScreen("Timer", "later");
        what.SetText("0:00");
        note.SetText($"{DurationText.InWords(ring.TimerLength / 1000)} are over");
        Host.Find("later").SetText("+1 min");
    }

    /// <summary>Lights the panel, or not. Call it once a pass.</summary>
    public void Pass()
    {
        bool lit = (Timekeeper.Milliseconds - _start) / HalfPeriod % 2 == 0;
        if (lit != Host.Lit)
        {
            Host.Lit = lit;
            Host.Touch();
        }
    }

    private void OnStop()
    {
        Timekeeper.Ringer.Stop();
        Host.Log("stopped");
        IsOver = true;
    }

    /// <summary>The alarm is put off, and the timer has a minute more. Back is that too: a gesture made by mistake stops no alarm.</summary>
    private void OnLater()
    {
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
