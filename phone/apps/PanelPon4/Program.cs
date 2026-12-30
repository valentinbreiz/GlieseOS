// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using PegasiOS.Sdk;

namespace PanelPon4;

/// <summary>
/// panelpon4, CanyonTurtle's Panel de Pon game for the WASM-4 console. The game is its
/// cartridge, panelpon4.wasm, as its author built it: the system runs it in the Wasm4 of
/// PanelPon4.xml. This app is the console around it: it reads the gamepad, says when the
/// cartridge's frames run and writes how fast under its screen.
/// <para>
/// A cartridge is written for 60 frames a second, whatever the phone does. The system calls
/// the app when it has the time to, which is less often on a slow phone: each call runs the
/// frames that are due since the last one.
/// </para>
/// </summary>
internal static class Program
{
    private const int FramesPerSecond = 60;

    /// <summary>How often the app asks to be called: twice a frame, so a frame never waits a whole one.</summary>
    private const int TickMilliseconds = 8;

    /// <summary>
    /// The most frames run in one call. A phone that falls further behind drops the rest: the
    /// game slows down instead of running further and further behind.
    /// </summary>
    private const int MaxFramesPerTick = 3;

    /// <summary>
    /// The longest time between two calls that is still the game's, in milliseconds. After a
    /// longer one the app was away (Home) or the phone stopped: every count starts again.
    /// </summary>
    private const int AwayMilliseconds = 500;

    /// <summary>How often the frame rate is written to the log, in seconds.</summary>
    private const int LogPeriodSeconds = 10;

    private static Element s_console;
    private static Element s_pad;
    private static Element s_status;

    /// <summary>When the count of frames started, on the phone's clock, and how many ran since.</summary>
    private static uint s_origin;
    private static int s_framesRun;
    private static bool s_counting;

    /// <summary>When the last call came, on the phone's clock.</summary>
    private static uint s_lastTick;

    /// <summary>The frames run since the line under the screen last changed, when that was, and what it says.</summary>
    private static int s_framesShown;
    private static uint s_shown;
    private static uint s_rateShown;

    /// <summary>The frames run and the calls that ran some since the log's last line, and when that was.</summary>
    private static int s_framesLogged;
    private static int s_callsLogged;
    private static uint s_logged;

    /// <summary>What the system calls once, when the app is loaded.</summary>
    public static void Start()
    {
        s_console = App.Find("console");
        s_pad = App.Find("pad");
        s_status = App.Find("status");
        App.Every(TickMilliseconds, Tick);
    }

    private static void Tick()
    {
        uint now = Phone.Uptime;
        if (!s_counting || now - s_lastTick > AwayMilliseconds)
        {
            s_counting = true;
            StartCounting(now);
        }

        s_lastTick = now;

        // The clock wraps, and so does the difference: it is right either way.
        long due = ((long)(now - s_origin) * FramesPerSecond / 1000) - s_framesRun;
        if (due <= 0)
        {
            return;
        }

        if (due > MaxFramesPerTick)
        {
            // Too far behind to catch up: the frames past these are dropped, and the game slows
            // down. The rates go on counting, so the line under the screen says how fast it runs.
            due = MaxFramesPerTick;
            s_origin = now;
            s_framesRun = -MaxFramesPerTick;
        }

        s_console.RunFrames((int)due, HeldButtons());

        s_framesRun += (int)due;
        if (s_framesRun >= FramesPerSecond)
        {
            // A second is done: counting from the next one keeps the numbers small.
            s_framesRun -= FramesPerSecond;
            s_origin += 1000;
        }

        s_framesShown += (int)due;
        s_framesLogged += (int)due;
        s_callsLogged++;
        ShowRate(now);
        LogRate(now);
    }

    /// <summary>
    /// The console's buttons that are held now. The gamepad is the app's, with its two action
    /// buttons named as WASM-4 names them: the first is the console's X, the second its Z.
    /// </summary>
    private static Wasm4Buttons HeldButtons()
    {
        PadButtons pad = s_pad.Buttons;
        Wasm4Buttons held = 0;
        held |= (pad & PadButtons.Left) != 0 ? Wasm4Buttons.Left : 0;
        held |= (pad & PadButtons.Right) != 0 ? Wasm4Buttons.Right : 0;
        held |= (pad & PadButtons.Up) != 0 ? Wasm4Buttons.Up : 0;
        held |= (pad & PadButtons.Down) != 0 ? Wasm4Buttons.Down : 0;
        held |= (pad & PadButtons.A) != 0 ? Wasm4Buttons.X : 0;
        held |= (pad & PadButtons.B) != 0 ? Wasm4Buttons.Z : 0;
        return held;
    }

    /// <summary>Once a second, writes under the screen how many frames ran in it.</summary>
    private static void ShowRate(uint now)
    {
        uint elapsed = now - s_shown;
        if (elapsed < 1000)
        {
            return;
        }

        uint rate = (uint)s_framesShown * 1000 / elapsed;
        s_framesShown = 0;
        s_shown = now;
        if (rate != s_rateShown)
        {
            s_rateShown = rate;
            s_status.SetText($"WASM-4, {rate} fps");
        }
    }

    private static void LogRate(uint now)
    {
        if (now - s_logged < LogPeriodSeconds * 1000)
        {
            return;
        }

        uint seconds = (now - s_logged) / 1000;
        App.Log($"{s_framesLogged / seconds} frames a second in {s_callsLogged / seconds} calls");
        s_framesLogged = 0;
        s_callsLogged = 0;
        s_logged = now;
    }

    /// <summary>Starts the count of frames from now, and the rates with it: the time before is not the game's.</summary>
    private static void StartCounting(uint now)
    {
        s_origin = now;
        s_framesRun = 0;
        s_shown = now;
        s_framesShown = 0;
        s_logged = now;
        s_framesLogged = 0;
        s_callsLogged = 0;
    }
}
