using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using Cosmos.Kernel.HAL.DriverKit;
using Cosmos.Kernel.System.Diagnostics;
using Cosmos.Kernel.System.Timers;
using GlieseOS.Apps;
using GlieseOS.Drivers;
using GlieseOS.Drivers.Bluetooth;
using GlieseOS.Drivers.Bluetooth.Link;
using GlieseOS.Drivers.Haptics;
using GlieseOS.Drivers.Machine;
using GlieseOS.Drivers.Power;
using GlieseOS.Drivers.Qualcomm;
using GlieseOS.Drivers.Rotary;
using GlieseOS.Drivers.Sdio;
using GlieseOS.Drivers.Touch;
using GlieseOS.Drivers.Wifi;
using GlieseOS.Drivers.Wifi.Wpa;
using GlieseOS.Hardware;
using GlieseOS.Notifications;
using GlieseOS.Network;
using GlieseOS.Shell.Watch;
using GlieseOS.Timekeeping;
#if INTERRUPT_PROBE
using GlieseOS.Drivers.Interrupts;
#endif

namespace GlieseOS.Diagnostics;

/// <summary>
/// What the watch's drivers found, as text, for <see cref="DiagnosticsServer"/> to send: a
/// part for each thing it is about, under its name in brackets, a figure or a few a line.
/// The devices and why one has no driver, the kernel (whether its timer calls back, which
/// the network needs), the watch's clock beside the machine's with what it times (the alarms,
/// the timer, the stopwatch), what the face costs, the network, the memory and what the apps
/// and the store said last, the battery as its power chip says it, the touchscreen, the crown, the WiFi
/// chip and its firmware, its radio with the networks the scan found, the join, the frames,
/// the card's bus, the Bluetooth chip and its line, in a build that reads the interrupt controller
/// (<c>-p:InterruptProbe=true</c>) what it held, then the stages the drivers named as they
/// started. The last line is <see cref="End"/>: a report without it was cut on the way.
/// <para>
/// It never holds the network's passphrase, nor a key worked out of it.
/// </para>
/// </summary>
internal static class DiagnosticsReport
{
    /// <summary>The last line of a whole report.</summary>
    public const string End = "end";

    private const ulong BytesPerMegabyte = 1024 * 1024;

    /// <summary>How often the timer is asked to call back, to count that it does.</summary>
    private const int TickMilliseconds = 100;

    /// <summary>The times the kernel's timer called back since it was asked to: 0 for good on a kernel that gets no interrupt from it.</summary>
    private static int s_ticks;

    /// <summary>
    /// When <see cref="Begin"/> was called. The processor's counter alone does not say how long
    /// the kernel has run: on the watch it goes on across a restart.
    /// </summary>
    private static long s_began;

    /// <summary>Counts the time from here on, and has the kernel's timer call back, for the report to say how many times it did.</summary>
    public static void Begin()
    {
        s_began = Stopwatch.GetTimestamp();
        if (TimerManager.IsEnabled && TimerManager.IsInitialized)
        {
            TimerManager.ScheduleRecurring(Tick, TimeSpan.FromMilliseconds(TickMilliseconds));
        }
    }

    /// <summary>Writes the report as things are now. The drivers go on meanwhile: two figures may be a moment apart.</summary>
    public static string Write()
    {
        StringBuilder report = new();
        Line(report, $"GlieseOS, up {(Stopwatch.GetTimestamp() - s_began) / Stopwatch.Frequency} s since its drivers started");
        Part(report, "devices", WriteDevices);
        Part(report, "kernel", WriteKernel);
        Part(report, "clock", WriteClock);
        Part(report, "face", WriteFace);
        Part(report, "network", WriteNetwork);
        Part(report, "apps", WriteApps);
        Part(report, "battery", WriteBattery);
        Part(report, "touch", WriteTouch);
        Part(report, "crown", WriteCrown);
        Part(report, "vibrator", WriteVibrator);
        Part(report, "wifi chip", WriteChip);
        Part(report, "radio", WriteRadio);
        Part(report, "join", WriteJoin);
        Part(report, "frames", WriteFrames);
        Part(report, "sd bus", WriteBus);
        Part(report, "bluetooth", WriteBluetooth);
#if INTERRUPT_PROBE
        Part(report, "interrupt controller", WriteController);
        Part(report, "start: interrupt controller", static text => WriteStages(text, DriverTrace.Interrupts));
#endif
        Part(report, "start: battery", static text => WriteStages(text, DriverTrace.Battery));
        Part(report, "start: touch", static text => WriteStages(text, DriverTrace.Touch));
        Part(report, "start: supplies", static text => WriteStages(text, DriverTrace.Supplies));
        Part(report, "start: crown", static text => WriteStages(text, DriverTrace.Crown));
        Part(report, "start: vibrator", static text => WriteStages(text, DriverTrace.Vibrator));
        Part(report, "start: wifi", static text => WriteStages(text, DriverTrace.Wifi));
        Part(report, "start: bluetooth", static text => WriteStages(text, DriverTrace.Bluetooth));
        Line(report, string.Empty);
        Line(report, End);
        return report.ToString();
    }

    /// <summary>Writes a part under its name. One that fails says so, and the others are still written.</summary>
    private static void Part(StringBuilder report, string name, Action<StringBuilder> write)
    {
        Line(report, string.Empty);
        Line(report, $"[{name}]");
        try
        {
            write(report);
        }
        catch (Exception exception)
        {
            Line(report, $"not written: {exception.Message}");
        }
    }

    private static void WriteDevices(StringBuilder report)
    {
        List<string> lines = MachineDevices.DescribeTree();
        for (int i = 0; i < lines.Count; i++)
        {
            Line(report, lines[i]);
        }
    }

    private static void WriteKernel(StringBuilder report)
    {
        Line(report, $"timer: {s_ticks} calls, one each {TickMilliseconds} ms expected");
        Line(report, $"driver kit worker: {YesNo(DriverDiagnostics.HasWorker)}");
        Line(report, $"threads: {SchedulerDiagnostics.ThreadCount}");
    }

    private static void WriteClock(StringBuilder report)
    {
        Line(report, $"machine: {Moment(DateTime.UtcNow)}");
        Line(report, $"watch: {Moment(SystemClock.Now)}, {ClockText.Offset(SystemClock.TimeOffset)}, {(SystemClock.IsSetByHand ? "set by hand" : SystemClock.IsFromNetwork ? $"from {SystemClock.Server}" : "the machine's")}{(SystemClock.IsAutomatic ? string.Empty : ", no server asked")}");
        string next = Timekeeper.Alarms.Next(SystemClock.Now, out DateTime at) is null ? "none on" : $"next {Moment(at)}";
        Line(report, $"alarms: {Timekeeper.Alarms.Alarms.Count}, {next}");
        Line(report, $"timer: {Timekeeper.Timer.State}, {DurationText.InWords(Timekeeper.Timer.Left(Timekeeper.Milliseconds) / 1000)} left");
        Line(report, $"ringing: {(Timekeeper.Ringer.Current is not Ring ring ? "nothing" : ring.Alarm is Alarm alarm ? $"alarm {Timekeeper.TimeOf(alarm)}" : "timer")}");
    }

    private static void WriteFace(StringBuilder report)
    {
        Line(report, $"wallpaper: {FaceFigures.Wallpaper}");
        Line(report, $"last minute: {FaceFigures.Frames} frames, {FaceFigures.FrameMicroseconds} us each");
        if (FaceFigures.Fractals > 0)
        {
            Line(report, $"fractals: {FaceFigures.Fractals} drawn");
            Line(report, $"last: {FaceFigures.LastFractal}");
            Line(report, $"slowest: {FaceFigures.SlowestFractal}");
        }
    }

    private static string Moment(DateTime time)
    {
        return $"{ClockText.TypedDate(time)} {ClockText.Digits(time.Hour, time.Minute, true)}:{ClockText.TwoDigits(time.Second)}";
    }

    private static void WriteApps(StringBuilder report)
    {
        ulong used = (MemoryDiagnostics.TotalPages - MemoryDiagnostics.FreePages) * MemoryDiagnostics.PageSizeBytes;
        Line(report, $"memory: {used / BytesPerMegabyte} MB used of {MemoryDiagnostics.RamSizeBytes / BytesPerMegabyte}, {MemoryDiagnostics.TotalCollections} collections");
        string[] lines = AppLog.Lines;
        for (int i = 0; i < lines.Length; i++)
        {
            Line(report, lines[i]);
        }
    }

    private static void WriteNetwork(StringBuilder report)
    {
        LinkStatus network = NetworkLink.Status;
        string state = network.State switch
        {
            LinkState.NoCard => "no card",
            LinkState.Off => "off",
            LinkState.Asking => "asking for an address",
            LinkState.NoAddress => "no address given",
            _ => "on",
        };
        Line(report, $"state: {state}");
        Line(report, $"network: {OrNone(network.Network)}");
        if (network.Problem.Length != 0)
        {
            Line(report, $"problem: {network.Problem}");
        }

        Line(report, $"address: {OrNone(network.Address)}, {(network.Setting.Automatic ? $"from a DHCP server, try {NetworkLink.Asked}" : "set by hand")}");
        Line(report, $"mask: {OrNone(network.SubnetMask)}");
        Line(report, $"gateway: {OrNone(network.Gateway)}");
        Line(report, $"dns: {OrNone(network.DnsServer)}");
        Line(report, $"hardware address: {OrNone(network.MacAddress)}");
        string echo = NetworkLink.EchoMilliseconds switch
        {
            NetworkLink.EchoNotAsked => "not asked",
            NetworkLink.EchoLost => "no answer",
            int milliseconds => $"{milliseconds} ms",
        };
        Line(report, $"echo from the gateway: {echo}");
    }

    /// <summary>The battery as it is now: each figure with the registers it came from, for them to be compared with what the bootloader says.</summary>
    private static void WriteBattery(StringBuilder report)
    {
        SpmiArbiter? bus = StateOf<SpmiArbiter>();
        if (bus is null)
        {
            Line(report, "no power chip");
            return;
        }

        if (StateOf<Pm5100>() is Pm5100 chip)
        {
            Line(report, $"chip: kind {chip.Kind:X}, model {chip.Model:X}, revision {chip.MajorRevision}.{chip.MinorRevision}");
            WriteReading(report, chip);
        }
        else
        {
            Line(report, "power chip not read");
        }

        Line(report, $"bus: version {bus.VersionNumber:X}, {bus.Channels} channels, {bus.Peripherals} peripherals, {bus.Writes} writes");
        Line(report, $"reads: {bus.Reads}, {bus.Failures} lost{(bus.Failures == 0 ? string.Empty : $", last {bus.LastFailure} at {bus.LastFailedAddress:X4}")}");
    }

    /// <summary>What the kernel's loop read of the battery last: the chip's bus takes one caller at a time, so nothing is read here.</summary>
    private static void WriteReading(StringBuilder report, Pm5100 chip)
    {
        if (Battery.Status is not BatteryStatus status || Battery.Estimate is not BatteryEstimate estimate)
        {
            Line(report, "battery not known");
            return;
        }

        BatteryReading battery = status.Reading;
        Line(report, $"charge: {status.Percent}% shown, {Tenths(estimate.Percent)} counted, {Tenths(estimate.PercentByVoltage)} by the voltage, {Tenths(estimate.RestMillivolts)} mV at rest");
        Line(report, $"battery: of {chip.BatteryKilohms} kOhm, taken for the one of {Battery.Profile?.Identifier}");
        Line(report, $"voltage: {battery.Millivolts} mV ({battery.Voltage:X4})");
        Line(report, $"current: {Milliamperes(battery.Microamperes)} ({(ushort)battery.Current:X4})");
        Line(report, $"at power on: {battery.MillivoltsAtPowerOn} mV ({battery.VoltageAtPowerOn:X4}), {Milliamperes(battery.MicroamperesAtPowerOn)} ({(ushort)battery.CurrentAtPowerOn:X4})");
        Line(report, $"gauge: {(battery.GaugeIsOn ? "on" : "off")}, measures {YesNo(battery.GaugeMeasures)}, battery {YesNo(battery.HasBattery)} ({battery.Status1:X2} {battery.Status2:X2} {battery.Status3:X2}, switch {battery.Switch:X2})");
        Line(report, $"charger: {battery.ChargerState} ({battery.Charger:X2}), plugged in {YesNo(battery.IsPluggedIn)} ({battery.Input:X2}), power path {battery.PowerPath:X2}, temperature {battery.Temperature:X2}");
        if (battery.Lost.Length != 0)
        {
            Line(report, $"not read: {battery.Lost}");
        }
    }

    /// <summary>A number above zero to a tenth.</summary>
    private static string Tenths(double value)
    {
        int tenths = (int)Math.Round(value * 10);
        return $"{tenths / 10}.{tenths % 10}";
    }

    /// <summary>A current to a tenth of a milliampere, with the way it goes.</summary>
    private static string Milliamperes(int microamperes)
    {
        int tenths = (Math.Abs(microamperes) + 50) / 100;
        return $"{tenths / 10}.{tenths % 10} mA {(microamperes < 0 ? "into" : "out of")} the battery";
    }

    private static void WriteTouch(StringBuilder report)
    {
        TouchScreen? touch = TouchScreen.Current;
        if (touch is null)
        {
            Line(report, "no touchscreen");
        }
        else
        {
            Nt38350 chip = touch.Chip;
            Line(report, $"firmware: {chip.FirmwareVersion}, {chip.MaxX}x{chip.MaxY}, read by the {(touch.PolledByKernel ? "kernel's loop" : "driver kit")}");
            Line(report, $"finger: {(touch.Down ? "down" : "up")} at {touch.X},{touch.Y}, last read {touch.LastStatus}");
            Line(report, $"reports: {touch.Reports} read, {touch.Failures} lost");
            Line(report, $"function pages: {touch.FunctionPages}, last {touch.LastFunction}/{touch.LastCode}, restarts {touch.Restarts}");
        }

        GeniI2cMaster? bus = StateOf<GeniI2cMaster>();
        Line(report, bus is null ? "no bus" : $"bus: {bus.Transfers} transfers, {bus.Failures} lost, last fault {bus.LastFault:X}");
    }

    private static void WriteCrown(StringBuilder report)
    {
        if (RotarySensor.Current is RotarySensor sensor)
        {
            Line(report, $"sensor: {sensor.Readings} readings, {sensor.Failures} lost, last {sensor.LastStatus}, read by the {(sensor.PolledByKernel ? "kernel's loop" : "driver kit")}");
            Line(report, $"turned: {sensor.Forward} steps forward, {sensor.Backward} back, light {sensor.Light}");
        }
        else
        {
            Line(report, "no sensor");
        }

        Line(report, StateOf<Pm5100>() is { HasCrownKey: true } ? $"key: {(Crown.IsPressed ? "down" : "up")}, pressed {Crown.Presses} times, {Crown.Failures} looks lost" : "no key");
    }

    /// <summary>The vibrator as the kernel's loop left it: nothing is asked of its chip here.</summary>
    private static void WriteVibrator(StringBuilder report)
    {
        if (VibratorMotor.Current is not VibratorMotor motor)
        {
            Line(report, "no vibrator");
            return;
        }

        Cs40l26 chip = motor.Chip;
        Line(report, $"chip: {chip.Kind:X} revision {chip.Revision:X}, {(chip.IsAwake ? "awake" : "asleep")}");
        Line(report, $"vibrations: {motor.Vibrations}, {motor.LeftOut} light ones left out, {motor.Failures} failed");
        Line(report, $"faults: {chip.FaultsSeen:X}, started again {chip.Restarts} times{(chip.Problem.Length == 0 ? string.Empty : $", last problem: {chip.Problem}")}");
    }

    private static void WriteChip(StringBuilder report)
    {
        Bcm4381? chip = StateOf<Bcm4381>();
        if (chip is null)
        {
            Line(report, "chip not read");
            return;
        }

        Line(report, $"chip: {chip.ChipNumber:X} revision {chip.Revision} package {chip.Package}, clock {chip.ClockState:X}");
        if (chip.FirmwareFailure is string failure)
        {
            Line(report, $"firmware failed: {failure}");
        }

        if (chip.Loader is not Bcm4381Loader loader)
        {
            Line(report, "firmware: none tried");
            return;
        }

        Line(report, chip.FirmwareRuns ? $"firmware: {chip.FirmwareVersion}, number {chip.FirmwareNumber:X}" : "firmware: not running");
        Line(report, chip.FirmwareRuns ? $"address: {chip.AddressText}" : "address: none");
        Line(report, $"memory: {loader.MemoryLength:X}");
        Line(report, $"start: clock after {loader.ClockMilliseconds} ms, function 2 after {loader.FunctionMilliseconds} ms");
    }

    private static void WriteRadio(StringBuilder report)
    {
        Bcm4381? chip = StateOf<Bcm4381>();
        if (chip?.RadioFailure is string failure)
        {
            Line(report, $"radio failed: {failure}");
        }

        if (chip?.Station is not BcmStation station)
        {
            Line(report, "no radio tried");
            return;
        }

        Line(report, $"scan: {(station.Scanned ? $"{station.ScanMilliseconds} ms" : "not over")}, {station.Networks.Count} networks, layout {station.ScanVersion}, country {OrNone(station.Country)}");
        Line(report, $"events: {station.Events}, {station.ScanEvents} of the scan's, {station.BadEvents} bad");
        Line(report, $"firmware can: supplicant {YesNo(station.Can("idsup"))}, sae {YesNo(station.Can("sae"))}");
        for (int i = 0; i < station.Networks.Count; i++)
        {
            WifiNetwork network = station.Networks[i];
            Line(report, $"heard: {network.Signal} dBm, channel {network.Channel}, {network.SecurityText}, {network.AddressText}, {(network.Name.Length == 0 ? "(hidden)" : network.Name)}");
        }
    }

    private static void WriteJoin(StringBuilder report)
    {
        Bcm4381? chip = StateOf<Bcm4381>();
        if (chip?.JoinFailure is string failure)
        {
            Line(report, $"join failed: {failure}");
        }

        if (chip?.Station is not BcmStation station || station.JoinStep == WifiJoinStep.NotTried)
        {
            Line(report, "no join tried");
            return;
        }

        string step = station.JoinStep switch
        {
            WifiJoinStep.NotHeard => "network not heard",
            WifiJoinStep.Refused => "refused",
            WifiJoinStep.Asked => "no link",
            WifiJoinStep.Linked => "no keys",
            WifiJoinStep.Joined => "on",
            _ => "left",
        };
        Line(report, station.JoinTarget is WifiNetwork target ? $"join: {step}, try {station.JoinTries}, channel {target.Channel}, {target.AddressText}" : $"join: {step}");
        Line(report, $"events: {OrNone(station.JoinEvents)}, link after {station.LinkMilliseconds} ms");
        Line(report, station.Handshake is WpaHandshake keys ? $"keys: {keys.Firsts} first, {keys.Thirds} third, {station.KeyMessagesSent} sent, {keys.GroupKeys} new broadcast keys, port open {YesNo(station.PortIsOpen)}" : "keys: none asked");
        Line(report, $"after the keys: {station.PacketsAfterKeys} packets, {station.AddressQuestions} arp, {station.InternetPackets} ip, {station.NewerInternetPackets} ip6, {station.LinkSignal} dBm");
        Line(report, $"card: {station.PacketsSent} packets sent, {station.PacketsHanded} received, {station.PacketsLost} lost");
    }

    private static void WriteFrames(StringBuilder report)
    {
        if (StateOf<Bcm4381>()?.Frames is not BcmFrames frames)
        {
            Line(report, "no frames");
            return;
        }

        Line(report, $"frames: {frames.Sent} sent, {frames.Read} read, {frames.Resent} sent again, {frames.Bad} bad");
        Line(report, $"read: {frames.Packets} packets, {frames.Empty} empty, {frames.Dropped} dropped{(frames.Dropped == 0 ? string.Empty : $", {frames.DroppedSaid}")}");
        Line(report, $"groups: {frames.Groups}, {frames.GroupFrames} frames in them, {frames.GroupsBad} bad, last {frames.LastGroupFrames} in {frames.LastGroupLength} bytes");
        if (frames.GroupFault.Length != 0)
        {
            Line(report, $"group fault: {frames.GroupFault}");
        }
    }

    private static void WriteBus(StringBuilder report)
    {
        Sw5100SdioBus? bus = StateOf<Sw5100SdioBus>();
        if (bus is null)
        {
            Line(report, "no card");
            return;
        }

        SdioCard card = bus.Card;
        SdhciMsmHost host = bus.Host;
        Line(report, $"card: {card.Vendor:X4}:{card.Device:X4}, conditions {card.OperatingConditions:X}, {bus.ClockHertz / 1000} kHz");
        Line(report, $"commands: {host.Commands}, {host.Failures} lost{(host.Failures == 0 ? string.Empty : $", {card.AskedAgain} asked again, last {host.LastLoss}")}");
        Line(report, $"first question: answered {bus.FoundBy}, try {bus.TriesMade}, asked alone {bus.Alone}, after a pause {bus.Paused}");
        Line(report, $"at start: delay line {host.DelayLineAtStart:X} {host.DelayLineStatusAtStart:X}, vendor {host.VendorSettings2AtStart:X}, control 2 {host.SecondControlAtStart:X}");
        Line(report, $"wake line: {(bus.HostWakeIsHigh ? "high" : "low")}");
    }

    /// <summary>
    /// The watch on the air. Anyone on the network can read this: no code of a pairing, nothing a
    /// phone wrote and not which phone it is.
    /// </summary>
    private static void WriteLink(StringBuilder report)
    {
        if (PhoneLink.Current is not PhoneLink link)
        {
            Line(report, "air: off");
            return;
        }

        string state = link.Failure is string failure ? $"off, {failure}" : !link.IsOn ? "turned off" : link.IsTrusted ? "a paired phone is there" : link.IsConnected ? "a phone is there, not paired" : "waiting for a phone";
        Line(report, $"air: {state}, \"{link.Name}\" {link.Address}");
        Line(report, $"links: {link.Links}, last ended by {link.LastEnd:X2}, {link.KeysMissing} keys missing, {(link.HasPhone ? "one phone known" : "no phone known")}");
        Line(report, $"pairings: {link.Pairing.Successes} done, {link.Pairing.Failures} failed (last {link.Pairing.LastFailure:X2}), random {link.Random.Draws} drawn {link.Random.Failures} not");
        Line(report, $"requests: {link.Service.Server.Requests}, {link.Service.Server.Refusals} refused (last {link.Service.Server.LastRefusal:X2}), messages of {link.Service.Server.MessageLength}, {(link.Service.IsHeard ? "listens" : "does not listen")}");
        Line(report, $"lines: {link.Service.Lines} in {link.Service.Bytes} bytes, {link.Service.TooLong} too long");
        NotificationBook book = PhoneNotifications.Book;
        Line(report, $"notifications: {book.Came} came, {book.All().Length} kept, {book.DismissedHere} dismissed here, {book.TakenBack} taken back by the phone, {PhoneNotifications.Feed.Unreadable} lines not read");
        Line(report, $"packets: {link.Packets?.Taken} taken, {link.Packets?.Dropped} dropped, {link.Packets?.Refused} refused, {link.Port.Lost} lost");
    }

    /// <summary>The Bluetooth chip and its serial line. Nothing is asked of the chip here: only its line's wires and its pins are read.</summary>
    private static void WriteBluetooth(StringBuilder report)
    {
        if (StateOf<Sw5100Uart>() is not Sw5100Uart line)
        {
            Line(report, "no line");
            return;
        }

        Line(report, $"line: {line.BitsPerSecond} bits a second, {line.Condition}, last fault {line.Engine.LastFault:X}");
        Line(report, $"alone: {line.MeasuredSpeed} bits a second for {Sw5100Uart.FirstSpeed}, {line.HeardRight} bytes heard, {line.Samples} looks a bit");
        if (StateOf<Bcm4381Bluetooth>() is not Bcm4381Bluetooth chip)
        {
            Line(report, "chip: no answer");
            return;
        }

        Line(report, $"chip: {(chip.VersionAtStart is BluetoothVersion first ? $"version {first}, \"{chip.NameAtStart}\"" : "not read")}, answered on try {chip.AnsweredTry}");
        if (chip.FirmwareFailure is string failure)
        {
            Line(report, $"firmware failed: {failure}");
        }

        Line(report, chip.FirmwareRuns && chip.Version is BluetoothVersion version ? $"firmware: version {version}, \"{chip.Name}\"" : "firmware: not running");
        Line(report, $"loaded: {chip.FirmwareCommands} commands in {chip.FirmwareMilliseconds} ms");
        WriteLink(report);
        Line(report, $"commands: {chip.Port.Commands}, {chip.Port.OtherEvents} other events (last {chip.Port.LastOtherEvent:X2}), {chip.Port.Noise} bytes of noise");
        Line(report, $"pins: {chip.Power.Condition}");
    }

#if INTERRUPT_PROBE
    /// <summary>
    /// The interrupt controller as it was when the drivers started: what the distributor says
    /// it is, the lines the processors share that are switched on and that wait, the first
    /// processor's own lines, as the kernel finds them and as the distributor holds them,
    /// then a line a processor. The timer the kernel armed holds one of the first processor's
    /// lines up, unless its interrupt is taken.
    /// </summary>
    private static void WriteController(StringBuilder report)
    {
        GicV3Probe? probe = StateOf<GicV3Probe>();
        if (probe is null || probe.Frames.Count == 0)
        {
            Line(report, "not read");
            return;
        }

        Line(report, $"distributor: {probe.Identity:X}, control {probe.ControlAtStart:X}, type {probe.TypeAtStart:X}, {probe.Lines} lines, by {(probe.RoutesByAffinity ? "frame" : "distributor")}");
        Line(report, $"shared lines: {probe.SharedEnabled} on, first {LineNumber(probe.FirstSharedEnabled)}, {probe.SharedPending} waiting, first {LineNumber(probe.FirstSharedPending)}");
        Line(report, $"first processor: on {GicV3Probe.LinesOf(probe.LinesEnabled)}, waiting {GicV3Probe.LinesOf(probe.LinesPending)}");
        Line(report, $"the distributor's: on {probe.DistributorEnabled:X}, waiting {probe.DistributorPending:X}");
        for (int i = 0; i < probe.Frames.Count; i++)
        {
            GicV3Frame frame = probe.Frames[i];
            Line(report, $"frame {i}: affinity {frame.Affinity:X}, type {frame.Type:X}, waker {frame.Waker:X}, on {frame.Enabled:X}, group {frame.Group:X}, waiting {frame.Pending:X}, taken {frame.Active:X}, priorities {frame.PrioritiesFrom16:X} {frame.PrioritiesFrom28:X}, configuration {frame.Configuration:X}");
        }
    }

    /// <summary>A line's number, or a dash for none.</summary>
    private static string LineNumber(int line)
    {
        return line < 0 ? "-" : line.ToString();
    }
#endif

    private static void WriteStages(StringBuilder report, string topic)
    {
        IReadOnlyList<string> stages = DriverTrace.Of(topic);
        if (stages.Count == 0)
        {
            Line(report, "nothing said");
        }

        for (int i = 0; i < stages.Count; i++)
        {
            Line(report, stages[i]);
        }
    }

    /// <summary>The state a driver left on its node, the first of that kind beneath the machine; null when none did.</summary>
    private static T? StateOf<T>()
        where T : class
    {
        DeviceNode? root = MachineDevices.Root;
        return root is null ? null : StateOf<T>(root);
    }

    private static T? StateOf<T>(DeviceNode node)
        where T : class
    {
        if (node.Binding?.DriverState is T state)
        {
            return state;
        }

        for (int i = 0; i < node.Children.Count; i++)
        {
            T? found = StateOf<T>(node.Children[i]);
            if (found is not null)
            {
                return found;
            }
        }

        return null;
    }

    private static void Line(StringBuilder report, string text)
    {
        report.Append(text).Append('\n');
    }

    private static string YesNo(bool value)
    {
        return value ? "yes" : "no";
    }

    private static string OrNone(string text)
    {
        return text.Length == 0 ? "none" : text;
    }

    /// <summary>Called by the kernel's timer, from its interrupt.</summary>
    private static void Tick()
    {
        s_ticks++;
    }
}
