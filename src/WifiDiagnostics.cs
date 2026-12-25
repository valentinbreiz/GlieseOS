using System;
using System.Collections.Generic;
using Cosmos.Kernel.System.Diagnostics;
using Cosmos.Kernel.System.Graphics;
using Cosmos.Kernel.System.Timers;
using GlieseOS.Drivers;
using GlieseOS.Drivers.Qualcomm;
using GlieseOS.Drivers.Sdio;
using GlieseOS.Drivers.Wifi;

namespace GlieseOS;

/// <summary>
/// What the WiFi chip's drivers found, written over the face in a build made to try them
/// (<c>-p:WifiDiagnostics=true</c>). Above the time, why the chip's firmware does not run
/// when it does not, else the first device with no driver. Under the time, a page of figures
/// (the chip, its card, the commands sent, and whether the kernel gets interrupts from its
/// timer, which the network needs), a page on the firmware (what it says it is, its address,
/// how long it took to start), then the stages the drivers named as they started, the last
/// ones first, three lines a page: a stage too long for the dial's shortest line goes on
/// the next.
/// </summary>
internal sealed class WifiDiagnostics : FaceDiagnostics
{
    /// <summary>The lines of stages a page holds: the lines further down the dial are too short for one.</summary>
    private const int StagesPerPage = 3;

    /// <summary>The most lines one stage is written on.</summary>
    private const int MostLinesAStage = 4;

    /// <summary>The pages of figures before the stages: the chip and its bus, then the firmware.</summary>
    private const int FigurePages = 2;

    /// <summary>How often the timer is asked to call back, to count that it does.</summary>
    private const int TickMilliseconds = 100;

    /// <summary>The starts of the paths of the chip's bus and of its card among the machine's devices.</summary>
    private const string BusPath = "platform:sdhci@";
    private const string CardPath = "sdio:";

    /// <summary>The times the kernel's timer called back since the start: 0 for good on a kernel that gets no interrupt from it.</summary>
    private static int s_ticks;

    /// <summary>The stages as the lines they are written on, and how many stages are in them.</summary>
    private readonly List<string> _lines = [];
    private int _stagesWrapped;

    /// <param name="left">Where the panel is on the screen.</param>
    /// <param name="panel">The panel's width and height.</param>
    public WifiDiagnostics(int left, int top, int panel)
        : base(left, top, panel)
    {
        if (TimerManager.IsEnabled && TimerManager.IsInitialized)
        {
            TimerManager.ScheduleRecurring(Tick, TimeSpan.FromMilliseconds(TickMilliseconds));
        }
    }

    /// <inheritdoc/>
    public override void Draw(Canvas screen)
    {
        Bcm4381? chip = StateOf<Bcm4381>();
        if (chip?.FirmwareFailure is string failure)
        {
            DrawAbove(screen, $"firmware: {failure}");
        }
        else
        {
            DrawDevices(screen, BusPath, CardPath);
        }

        int under = Under;
        List<string> lines = StageLines();
        int tracePages = (lines.Count + StagesPerPage - 1) / StagesPerPage;
        int page = (int)(Milliseconds / PageMilliseconds % (FigurePages + tracePages));
        if (page >= FigurePages)
        {
            // The first page of stages holds the last ones named: where a start stopped.
            page -= FigurePages - 1;
            DrawLine(screen, $"wifi {page}/{tracePages}", under);
            int first = Math.Max(0, lines.Count - (page * StagesPerPage));
            int end = lines.Count - ((page - 1) * StagesPerPage);
            for (int i = first; i < end; i++)
            {
                under += LineHeight;
                DrawLine(screen, lines[i], under);
            }

            return;
        }

        Sw5100SdioBus? bus = StateOf<Sw5100SdioBus>();
        if (page == 1)
        {
            DrawFirmware(screen, chip, bus, under);
            return;
        }

        DrawLine(screen, chip is null ? "chip not read" : $"chip {chip.ChipNumber:X} r{chip.Revision} p{chip.Package} {chip.ClockState:X}", under);
        under += LineHeight;

        if (bus is null)
        {
            DrawLine(screen, "no card", under);
        }
        else
        {
            SdioCard card = bus.Card;
            DrawLine(screen, $"card {card.Vendor:X4}:{card.Device:X4} {card.OperatingConditions:X}", under);
            under += LineHeight;
            string wake = bus.HostWakeIsHigh ? "high" : "low";
            DrawLine(screen, $"cmd {bus.Host.Commands} lost {bus.Host.Failures} wake {wake}", under);
        }

        under += LineHeight;
        string worker = DriverDiagnostics.HasWorker ? "worker" : "inline";
        DrawLine(screen, $"irq {s_ticks} {worker} thr {SchedulerDiagnostics.ThreadCount}", under);
    }

    /// <summary>The page on the firmware: what it says it is, its address, the chip's memory, and how long the start took.</summary>
    private void DrawFirmware(Canvas screen, Bcm4381? chip, Sw5100SdioBus? bus, int under)
    {
        if (chip is null || chip.Loader is null)
        {
            DrawLine(screen, "no firmware tried", under);
            return;
        }

        Bcm4381Loader loader = chip.Loader;
        DrawLine(screen, chip.FirmwareRuns ? $"fw {chip.FirmwareVersion}" : "fw not running", under);
        under += LineHeight;
        DrawLine(screen, chip.FirmwareRuns ? $"mac {chip.AddressText}" : "no address", under);
        under += LineHeight;
        DrawLine(screen, $"id {chip.FirmwareNumber:X} ram {loader.MemoryLength:X}", under);
        under += LineHeight;
        uint kilohertz = bus is null ? 0 : bus.ClockHertz / 1000;
        DrawLine(screen, $"up {loader.ClockMilliseconds}+{loader.FunctionMilliseconds} ms {kilohertz} kHz", under);
    }

    /// <summary>
    /// The stages named so far, each cut at its spaces into lines that fit the last line of
    /// a page, the dial's shortest. The trace only grows: the stages named since the last
    /// time are added.
    /// </summary>
    private List<string> StageLines()
    {
        IReadOnlyList<string> trace = DriverTrace.Of(DriverTrace.Wifi);
        for (; _stagesWrapped < trace.Count; _stagesWrapped++)
        {
            _lines.AddRange(WrapUnder(trace[_stagesWrapped], StagesPerPage, MostLinesAStage));
        }

        return _lines;
    }

    /// <summary>Called by the kernel's timer, from its interrupt.</summary>
    private static void Tick()
    {
        s_ticks++;
    }
}
