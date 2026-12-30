// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;
using GlieseOS.Apps;
using GlieseOS.Apps.Clock;

namespace GlieseOS.Shell.Phone.Screens;

/// <summary>
/// Clock on the phone's screen. Its code is the system's (<see cref="ClockApp"/>), the same as
/// on a watch, and it lives as a package's app does: loaded when its screen is first opened, it
/// waits where it was while another one is shown, and Back from its first page ends it. What it
/// timed goes on.
/// </summary>
internal sealed class ClockScreen : Screen
{
    /// <summary>The rows of a card that fit between the title and a button, on the shortest page that has both.</summary>
    private const int MostCardRows = 12;

    private AppHost? _app;

    /// <summary>The minute the app last wrote, -1 to have it write again.</summary>
    private int _minute = -1;

    public ClockScreen(PhoneShell shell) : base(shell, ClockApp.Name)
    {
    }

    /// <summary>What rang over the screen may have changed what it says.</summary>
    public override void Shown()
    {
        _minute = -1;
        if (Screen is null)
        {
            // Its code threw the last time: what it left goes.
            RemoveAll();
        }
    }

    public override void Left()
    {
        End();
    }

    public override void Update()
    {
        Run(base.Update);
    }

    public override void Tick(DateTime now)
    {
        Run(() => Step(now));
    }

    public override void Refresh()
    {
        base.Refresh();
        if (Screen is { LeaveRequested: true } layout)
        {
            layout.LeaveRequested = false;
            Shell.Leave(this);
        }
    }

    private void Step(DateTime now)
    {
        if (_app is null)
        {
            if (Children.Count == 0)
            {
                Load();
            }

            return;
        }

        if (now.Minute != _minute)
        {
            _minute = now.Minute;
            _app.MinuteChanged?.Invoke();
        }

        _app.Passed?.Invoke();
        Refresh();
    }

    private void Load()
    {
        AppHost app = new(ClockApp.Name, ContentWidth, ClockApp.LayoutFile, EmbeddedFiles.ReadText(ClockApp.LayoutFile), MostCardRows);
        new ClockApp().Start(app);
        Show(app.Screen);
        _app = app;
        Process = Shell.Processes.Start(ClockApp.Name, Stop, () => Shell.Open(this));
        Shell.Processes.Foreground = Process;
        Refresh();
    }

    /// <summary>Runs code of the app's. One that throws ends it, with the reason on the screen: the shell goes on.</summary>
    private void Run(Action code)
    {
        try
        {
            code();
        }
        catch (Exception ex)
        {
            AppLog.Write("GlieseOS", $"app {ClockApp.Name}: Stopped: {ex.Message}");
            _app = null;
            EndProcess();
            ShowNotice($"Stopped: {ex.Message}");
        }
    }

    /// <summary>The Task Manager asked for the app's end.</summary>
    private void Stop()
    {
        End();
        Shell.Close(this);
    }

    private void End()
    {
        _app = null;
        EndProcess();
        RemoveAll();
    }

    private void EndProcess()
    {
        if (Process is not null)
        {
            Shell.Processes.Remove(Process);
            Process = null;
        }
    }
}
