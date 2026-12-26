using System;
using System.Collections.Generic;
using Cosmos.Kernel.System.Diagnostics;
using Cosmos.Kernel.System.Graphics;
using Cosmos.Kernel.System.Timers;
using GlieseOS.Drivers;
#if INTERRUPT_PROBE
using GlieseOS.Drivers.Interrupts;
#endif
using GlieseOS.Drivers.Qualcomm;
using GlieseOS.Drivers.Sdio;
using GlieseOS.Drivers.Wifi;
using GlieseOS.Drivers.Wifi.Wpa;

namespace GlieseOS;

/// <summary>
/// What the WiFi chip's drivers found, written over the face in a build made to try them
/// (<c>-p:WifiDiagnostics=true</c>). Above the time, why the chip's firmware does not run,
/// why its scan did not end or why the network is not joined, else the first device with no
/// driver. Under the time, a page of figures (the chip, its card, the commands sent, and
/// whether the kernel gets interrupts from its timer, which the network needs), a page on
/// the firmware (what it says it is, its address, how long it took to start), a page on its
/// radio (the scan, the events, what the firmware can do), a page on the join (how far it
/// got, the events, the exchange of keys, what the network then broadcast), a page on the
/// bus (what got the card's first question answered, and what the controller read before
/// anything was written to it), a page on the frames (the groups the firmware sent and the
/// frames in them, what was dropped and of which kind), a page on the network (the address
/// the watch was given, what the gateway answered, the packets), in a build that reads the interrupt
/// controller (<c>-p:InterruptProbe=true</c>) five pages on what it held, the networks
/// the scan found, the strongest first, three a page, then the last stages the drivers
/// named as they started, the last ones first, three lines a page: a stage too long for
/// the dial's shortest line goes on the next.
/// </summary>
internal sealed class WifiDiagnostics : FaceDiagnostics
{
    /// <summary>The lines of stages a page holds: the lines further down the dial are too short for one.</summary>
    private const int StagesPerPage = 3;

    /// <summary>The most lines one stage is written on.</summary>
    private const int MostLinesAStage = 4;

    /// <summary>The pages on the interrupt controller, in a build that reads it: the distributor, the first processor's lines as read and as numbers, the other processors.</summary>
#if INTERRUPT_PROBE
    private const int ControllerPages = 5;
#else
    private const int ControllerPages = 0;
#endif

    /// <summary>The pages of figures before the networks: the chip and its card, the firmware, its radio, the join, the bus, the frames, the network, then the interrupt controller's.</summary>
    private const int DriverPages = 7;
    private const int FigurePages = DriverPages + ControllerPages;

    /// <summary>The networks a page holds, and the most pages of them and of stages that are shown.</summary>
    private const int NetworksPerPage = 3;
    private const int MostNetworkPages = 4;
    private const int MostStagePages = 12;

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
        else if (chip?.RadioFailure is string radio)
        {
            DrawAbove(screen, $"radio: {radio}");
        }
        else if (chip?.JoinFailure is string join)
        {
            DrawAbove(screen, $"join: {join}");
        }
        else
        {
            DrawDevices(screen, BusPath, CardPath);
        }

        int under = Under;
        List<string> lines = StageLines();
        BcmStation? station = chip?.Station;
        int networks = station is null ? 0 : station.Networks.Count;
        int networkPages = Math.Min(MostNetworkPages, (networks + NetworksPerPage - 1) / NetworksPerPage);
        int tracePages = Math.Min(MostStagePages, (lines.Count + StagesPerPage - 1) / StagesPerPage);
        int page = (int)(Milliseconds / PageMilliseconds % (FigurePages + networkPages + tracePages));
        if (page >= FigurePages && page < FigurePages + networkPages)
        {
            page -= FigurePages;
            DrawLine(screen, $"net {page + 1}/{networkPages} of {networks}", under);
            for (int i = page * NetworksPerPage; i < networks && i < (page + 1) * NetworksPerPage; i++)
            {
                // The name comes last: it is what a line too long for the dial loses.
                WifiNetwork network = station!.Networks[i];
                under += LineHeight;
                DrawLine(screen, $"{network.Signal} {network.Channel} {network.SecurityText} {(network.Name.Length == 0 ? "(hidden)" : network.Name)}", under);
            }

            return;
        }

        if (page >= FigurePages)
        {
            // The first page of stages holds the last ones named: where a start stopped.
            page -= FigurePages + networkPages - 1;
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

        if (page == 2)
        {
            DrawRadio(screen, chip, under);
            return;
        }

        if (page == 3)
        {
            DrawJoin(screen, chip?.Station, under);
            return;
        }

        if (page == 4)
        {
            DrawBus(screen, bus, under);
            return;
        }

        if (page == 5)
        {
            DrawFrames(screen, chip?.Frames, under);
            return;
        }

        if (page == 6)
        {
            DrawNetwork(screen, chip?.Station, under);
            return;
        }

#if INTERRUPT_PROBE
        if (page >= DriverPages)
        {
            DrawController(screen, StateOf<GicV3Probe>(), page - DriverPages, under);
            return;
        }
#endif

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

    /// <summary>The page on the firmware's radio: the scan, the events read, what the firmware keeps to and can do, and the frames that carried a packet, were dropped, were no event, or carried nothing.</summary>
    private void DrawRadio(Canvas screen, Bcm4381? chip, int under)
    {
        BcmStation? station = chip?.Station;
        if (chip is null || station is null)
        {
            DrawLine(screen, "no radio tried", under);
            return;
        }

        DrawLine(screen, station.Scanned ? $"scan {station.Networks.Count} nets {station.ScanMilliseconds} ms" : $"no scan, {station.Networks.Count} nets", under);
        under += LineHeight;
        DrawLine(screen, $"ev {station.Events} scan {station.ScanEvents} bad {station.BadEvents}", under);
        under += LineHeight;
        DrawLine(screen, $"v{station.ScanVersion} {station.Country} sup {YesNo(station.Can("idsup"))} sae {YesNo(station.Can("sae"))}", under);
        under += LineHeight;
        BcmFrames? frames = chip.Frames;
        DrawLine(screen, frames is null ? "no frames" : $"pk {frames.Packets} dr {frames.Dropped} ot {station.OtherPackets} em {frames.Empty}", under);
    }

    /// <summary>The page on the join: how far it got and on which channel, the events of its last try, the messages of the exchange of keys that came and went, and what the network broadcast once the keys were in.</summary>
    private void DrawJoin(Canvas screen, BcmStation? station, int under)
    {
        if (station is null || station.JoinStep == WifiJoinStep.NotTried)
        {
            DrawLine(screen, "no join tried", under);
            return;
        }

        string step = station.JoinStep switch
        {
            WifiJoinStep.NotHeard => "not heard",
            WifiJoinStep.Refused => "refused",
            WifiJoinStep.Asked => "no link",
            WifiJoinStep.Linked => "no keys",
            WifiJoinStep.Joined => "on",
            _ => "left",
        };
        WifiNetwork? target = station.JoinTarget;
        DrawLine(screen, target is null ? $"join {step}" : $"join {step} try {station.JoinTries} ch {target.Channel}", under);
        under += LineHeight;
        DrawLine(screen, $"ev {(station.JoinEvents.Length == 0 ? "none" : station.JoinEvents)}", under);
        under += LineHeight;
        WpaHandshake? keys = station.Handshake;
        DrawLine(screen, keys is null ? "no keys asked" : $"key {keys.Firsts}/{keys.Thirds} out {station.KeyMessagesSent} port {YesNo(station.PortIsOpen)}", under);
        under += LineHeight;
        DrawLine(screen, $"rx {station.PacketsAfterKeys} arp {station.AddressQuestions} ip {station.InternetPackets} {station.LinkSignal}", under);
    }

    /// <summary>The page on the network: how far the watch got and how many times it asked, its address, the gateway and what an echo from it took, and the packets sent, handed to the kernel and lost.</summary>
    private void DrawNetwork(Canvas screen, BcmStation? station, int under)
    {
        WatchNetworkStatus network = WatchNetwork.Status;
        string state = network.State switch
        {
            WatchNetworkState.NoCard => "no card",
            WatchNetworkState.Off => "off",
            WatchNetworkState.Asking => "asking",
            WatchNetworkState.NoAddress => "no address",
            _ => "on",
        };
        DrawLine(screen, $"net {state} try {WatchNetwork.Asked}", under);
        under += LineHeight;
        DrawLine(screen, network.Address.Length == 0 ? "no address" : $"ip {network.Address}", under);
        under += LineHeight;
        string echo = WatchNetwork.EchoMilliseconds switch
        {
            -2 => "not asked",
            -1 => "no echo",
            int milliseconds => $"{milliseconds} ms",
        };
        DrawLine(screen, network.Gateway.Length == 0 ? "no gateway" : $"gw {network.Gateway} {echo}", under);
        under += LineHeight;
        DrawLine(screen, station is null ? "no packets" : $"out {station.PacketsSent} in {station.PacketsHanded} lost {station.PacketsLost}", under);
    }

    /// <summary>
    /// The page on the bus: what got the card's first question answered and on which try, the
    /// delay line's settings and status, Qualcomm's second settings and the second control
    /// register as the controller read them before anything was written, and how the question
    /// went when it was asked again alone and after a pause.
    /// </summary>
    private void DrawBus(Canvas screen, Sw5100SdioBus? bus, int under)
    {
        if (bus is null)
        {
            DrawLine(screen, "no bus", under);
            return;
        }

        SdhciMsmHost host = bus.Host;
        DrawLine(screen, $"found {bus.FoundBy}, try {bus.TriesMade}", under);
        under += LineHeight;
        DrawLine(screen, $"dll {host.DelayLineAtStart:X} {host.DelayLineStatusAtStart:X}", under);
        under += LineHeight;
        DrawLine(screen, $"fn {host.VendorSettings2AtStart:X} c2 {host.SecondControlAtStart:X}", under);
        under += LineHeight;
        DrawLine(screen, $"a {bus.Alone} p {bus.Paused}", under);
    }

    /// <summary>
    /// The page on the frames: the groups read whole, the frames taken out of them and the
    /// groups that did not check; the frames dropped, with the kind and the length of the
    /// first ones; what the last group that did not check had wrong; and how many frames
    /// the last group read held, in how many bytes.
    /// </summary>
    private void DrawFrames(Canvas screen, BcmFrames? frames, int under)
    {
        if (frames is null)
        {
            DrawLine(screen, "no frames", under);
            return;
        }

        DrawLine(screen, $"gl {frames.Groups} fr {frames.GroupFrames} bad {frames.GroupsBad}", under);
        under += LineHeight;
        DrawLine(screen, frames.Dropped == 0 ? "dr 0" : $"dr {frames.Dropped} {frames.DroppedSaid}", under);
        under += LineHeight;
        DrawLine(screen, frames.GroupFault.Length == 0 ? "no fault" : frames.GroupFault, under);
        under += LineHeight;
        DrawLine(screen, frames.Groups == 0 ? "no group" : $"last {frames.LastGroupFrames} in {frames.LastGroupLength}", under);
    }

#if INTERRUPT_PROBE
    /// <summary>
    /// The pages on the interrupt controller as it was when the drivers started. The first:
    /// what the distributor says it is, its control and type registers, and how many of the
    /// lines the processors share are switched on and wait, with the first of each. The
    /// second, the first processor's frame as read: who it is and whether it is awake, its
    /// lines switched on and their groups, the ones that wait, the ones taken. The third,
    /// the same lines as numbers, with the priorities of lines 16 to 19 and 28 to 31 and how
    /// lines 16 to 31 are read: the timer the kernel armed holds one of them up, unless its
    /// interrupt is taken. The fourth, the other processors: who each is, its lines that wait,
    /// and how many are switched on. The fifth, where the third found those numbers, the frame
    /// or the distributor, and what the distributor held for the same lines.
    /// </summary>
    private void DrawController(Canvas screen, GicV3Probe? probe, int page, int under)
    {
        if (probe is null || probe.Frames.Count == 0)
        {
            DrawLine(screen, "no gic read", under);
            return;
        }

        if (page == 0)
        {
            DrawLine(screen, $"gic {probe.Identity:X} ctl {probe.ControlAtStart:X}", under);
            under += LineHeight;
            DrawLine(screen, $"typ {probe.TypeAtStart:X} lines {probe.Lines}", under);
            under += LineHeight;
            DrawLine(screen, $"spi on {probe.SharedEnabled} pe {probe.SharedPending}", under);
            under += LineHeight;
            DrawLine(screen, $"first {Line(probe.FirstSharedEnabled)} {Line(probe.FirstSharedPending)}", under);
            return;
        }

        GicV3Frame own = probe.Frames[0];
        if (page == 1)
        {
            DrawLine(screen, $"rd0 {own.Affinity:X} {own.Type:X} wk {own.Waker:X}", under);
            under += LineHeight;
            DrawLine(screen, $"en {own.Enabled:X} gr {own.Group:X}", under);
            under += LineHeight;
            DrawLine(screen, $"pe {own.Pending:X}", under);
            under += LineHeight;
            DrawLine(screen, $"ac {own.Active:X}", under);
            return;
        }

        if (page == 2)
        {
            DrawLine(screen, $"waiting {GicV3Probe.LinesOf(probe.LinesPending)}", under);
            under += LineHeight;
            DrawLine(screen, $"on {GicV3Probe.LinesOf(probe.LinesEnabled)}", under);
            under += LineHeight;
            DrawLine(screen, $"pri {own.PrioritiesFrom16:X} {own.PrioritiesFrom28:X}", under);
            under += LineHeight;
            DrawLine(screen, $"cfg {own.Configuration:X}", under);
            return;
        }

        if (page == 4)
        {
            DrawLine(screen, probe.RoutesByAffinity ? "lines by frame" : "lines by dist", under);
            under += LineHeight;
            DrawLine(screen, $"dist on {probe.DistributorEnabled:X}", under);
            under += LineHeight;
            DrawLine(screen, $"dist pe {probe.DistributorPending:X}", under);
            return;
        }

        DrawLine(screen, $"frames {probe.Frames.Count}", under);
        for (int i = 1; i < probe.Frames.Count; i++)
        {
            GicV3Frame other = probe.Frames[i];
            under += LineHeight;
            DrawLine(screen, $"rd{i} {other.Affinity:X} pe {other.Pending:X} on {GicV3Probe.Count(other.Enabled)}", under);
        }
    }

    /// <summary>A line's number, or a dash for none.</summary>
    private static string Line(int line)
    {
        return line < 0 ? "-" : line.ToString();
    }
#endif

    private static string YesNo(bool value)
    {
        return value ? "yes" : "no";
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
