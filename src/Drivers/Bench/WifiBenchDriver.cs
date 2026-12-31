using System;
using System.Collections.Generic;
using Cosmos.Kernel.HAL.DriverKit;
using Cosmos.Kernel.HAL.DriverKit.Buses.Platform;
using Cosmos.Kernel.HAL.DriverKit.Buses.Synthetic;
using Cosmos.Kernel.System.Diagnostics;
using Cosmos.Kernel.System.Timers;
using GlieseOS.Diagnostics;
using GlieseOS.Drivers.Bench.Models;
using GlieseOS.Drivers.Machine;
using GlieseOS.Drivers.Power;
using GlieseOS.Drivers.Qualcomm;
using GlieseOS.Drivers.Rpm;
using GlieseOS.Drivers.Spmi;
using GlieseOS.Drivers.Wifi;
#if NETWORK_DIAGNOSTICS
using System.Text;
using System.Threading;
#endif
#if INTERRUPT_PROBE
using Cosmos.Kernel.HAL.DriverKit.Resources;
#endif
#if INTERRUPT_PROBE
using GlieseOS.Drivers.Interrupts;
#endif

namespace GlieseOS.Drivers.Bench;

/// <summary>
/// The description of a machine that is not one: the bus of the watch's WiFi chip with models
/// in the place of its registers and of the chip, set to what a watch read of its own
/// (<see cref="WifiWatchState"/>), and the bus of its power chip over models as well. It
/// publishes the nodes the watch's own description publishes, so the drivers of the buses and
/// of the chips run as on the watch, in a virtual machine. Only a kernel built with <c>-p:WifiBench=true</c> has it, and only a
/// device tree that names the bench starts it.
/// </summary>
[Driver]
internal sealed class WifiBenchDriver : Driver
{
    /// <summary>What the root of the bench's device tree says it is.</summary>
    public const string Compatible = "glieseos,wifi-bench";

    /// <summary>
    /// What the root says of the same bench with a controller that takes the first question,
    /// holds its answer and says nothing, as the watch's did on four starts of nine, until it
    /// is reset whole, and whose buffer holds two blocks: the question is then asked every way
    /// the bus's driver has, the card is found on the third try, and the firmware goes in 32
    /// blocks a command. That a reset brings the watch's card back is not known: it is the
    /// last thing the driver tries, so it is the one that runs all the others.
    /// </summary>
    public const string LostCompatible = "glieseos,wifi-bench-lost";

    /// <summary>The blocks that controller's buffer holds, and the reads its lines take to move one.</summary>
    private const int HeldBlocks = 2;
    private const int ReadsABlock = 4;

    /// <summary>The key of the bench's node on the synthetic bus.</summary>
    public const string Key = "wifi-bench";

#if INTERRUPT_PROBE
    /// <summary>
    /// The interrupt controller of QEMU's virt machine when it is given a GICv3: its
    /// distributor, then its processors' frames. This one is no model: the reading of the
    /// watch's controller runs here against the machine's own.
    /// </summary>
    private const ulong VirtDistributorBase = 0x08000000;
    private const ulong VirtDistributorLength = 0x10000;
    private const ulong VirtFramesBase = 0x080A0000;
    private const ulong VirtFramesLength = 0x80000;
#endif

    /// <summary>The address of the model's network that whoever tries Settings on the bench may set by hand: the router answers it too.</summary>
    private static readonly byte[] s_addressByHand = [192, 168, 77, 50];

    /// <summary>How long the chip is given to look around and to join, and the time between two looks at it.</summary>
    private const int SettleMilliseconds = 60000;
    private const int LookMilliseconds = 50;

    private static BenchLedger? s_ledger;

#if NETWORK_DIAGNOSTICS
    /// <summary>How long the watch's report is waited for.</summary>
    private const int ReportMilliseconds = 20000;

    /// <summary>Who reads the watch's report from the model's network, until what it read is written.</summary>
    private static ModelReader? s_reader;
#endif

    private readonly DeviceMatch[] _matches = [SyntheticMatch.Key(Key)];

    /// <inheritdoc/>
    public override string Name => nameof(WifiBenchDriver);

    /// <inheritdoc/>
    public override ReadOnlySpan<DeviceMatch> Matches => _matches;

    /// <summary>
    /// Writes to the kernel's log how the bench's devices fared and what the models refused,
    /// for whoever runs the bench to read. Call it once the drivers have started.
    /// </summary>
    public static void Report()
    {
        // The chip looks around and joins on a thread of its own.
        for (int waited = 0; !WifiRadio.IsSettled && waited < SettleMilliseconds; waited += LookMilliseconds)
        {
            TimerManager.Wait(LookMilliseconds);
        }

        List<string> lines = MachineDevices.Describe();
        for (int i = 0; i < lines.Count; i++)
        {
            Write($"node {lines[i]}");
        }

        IReadOnlyList<string> stages = DriverTrace.Of(DriverTrace.Wifi);
        for (int i = 0; i < stages.Count; i++)
        {
            Write($"stage {stages[i]}");
        }

        BenchLedger? ledger = s_ledger;
        if (ledger is null)
        {
            Write("not started");
            return;
        }

        for (int i = 0; i < ledger.Violations.Count; i++)
        {
            Write($"refused {ledger.Violations[i]}");
        }

        Write($"violations {ledger.Violations.Count}");
    }

    /// <summary>
    /// Writes to the kernel's log what the models refused in all, once the kernel has an
    /// address on their network, and before it, in a build with the network diagnostics, the
    /// report a machine of that network read from the watch. Thread context: it is waited for.
    /// </summary>
    public static void ReportNetwork()
    {
        BenchLedger? ledger = s_ledger;
        if (ledger is null)
        {
            return;
        }

#if NETWORK_DIAGNOSTICS
        WriteReport();
#endif
        for (int i = 0; i < ledger.Violations.Count; i++)
        {
            Write($"on the network, refused {ledger.Violations[i]}");
        }

        Write($"on the network, refused in all {ledger.Violations.Count}");
    }

    /// <summary>Publishes the WiFi chip's bus over the models. Thread context.</summary>
    public override ProbeResult Probe(DeviceBinding binding)
    {
        BenchLedger ledger = new();
        s_ledger = ledger;
        uint[] dataPins = PixelWatch3Driver.WifiBusDataPins;
        SdccClockModel clocks = new(ledger);
        PinControllerModel pins = new(ledger, PinControllerModel.SocPinCount);
        WifiChipModel chip = new(ledger, pins, PixelWatch3Driver.WifiPowerPin);
        PowerLinesModel lines = new(ledger);
        chip.BusHasVoltage = () => lines.WifiIsOn;
        chip.Firmware.Router.AddressByHand = s_addressByHand;
#if NETWORK_DIAGNOSTICS
        s_reader = new ModelReader(ledger, DiagnosticsServer.Port);
        chip.Firmware.Router.Reader = s_reader;
#endif
        SdControllerModel controller = new(
            ledger,
            clocks,
            pins,
            chip,
            PixelWatch3Driver.WifiBusClockPin,
            PixelWatch3Driver.WifiBusCommandPin,
            dataPins,
            PixelWatch3Driver.WifiBusPinFunction);
        WifiWatchState.Apply(clocks, pins, controller, chip, dataPins[0]);
        if (DeviceTreeRoot.IsCompatible(LostCompatible))
        {
            // And its buffer holds two blocks, with lines slow enough for both to fill:
            // what the watch's controller is taken to be since it lost its first command
            // of several blocks.
            controller.UnsaidUntilBlockReset = true;
            controller.BufferBlocks = HeldBlocks;
            controller.ReadsBetweenBlocks = ReadsABlock;
        }

        SdhciMsmBoard board = new(
            PixelWatch3Driver.WifiBusClockPin,
            PixelWatch3Driver.WifiBusCommandPin,
            dataPins,
            PixelWatch3Driver.WifiBusPinFunction,
            PixelWatch3Driver.WifiPowerPin,
            PixelWatch3Driver.WifiWakePin,
            PixelWatch3Driver.WifiHostWakePin,
            new BenchRegisters(controller, clocks, pins))
        {
            SupplyLine = PixelWatch3Supplies.WifiBus.Line,
        };

        // The bus of the power chip, over its models. The arbiter's is a bench of its own: its
        // three blocks of registers are in the order of its node's windows.
        SpmiArbiterBoard power = new(
            PixelWatch3Driver.PowerBusEnvironment,
            [new SpmiDevice(PixelWatch3Driver.PowerChip, [Pm5100Driver.Compatible]), new SpmiDevice(PixelWatch3Driver.PowerChipLines, [Pm5100LinesDriver.Compatible])],
            new SpmiArbiterModel(ledger, new PowerChipModel(ledger), PixelWatch3Driver.PowerBusEnvironment, lines))
        {
            Writable = PixelWatch3Driver.PowerBusWritable,
        };
        binding.PublishChild(new PlatformIdentity($"spmi@{PixelWatch3Driver.PowerBusBase:x}", [SpmiArbiterDriver.Compatible]), [], [], power);

        // An RPM that lets go of what is not asked for: the chip is there only if its bus's
        // voltage is asked for, and before the bus starts.
        RpmBoard rpm = new(PixelWatch3Supplies.All, new RpmModel(ledger, lines, PixelWatch3Supplies.All) { LetsGoOfLines = true });
        binding.PublishChild(new PlatformIdentity($"rpm@{PixelWatch3Driver.RpmMemoryBase:x}", [RpmDriver.Compatible]), [], [], rpm);

        // No memory window: the bus's driver takes its registers from the board's bench.
        SimpleBus buses = new(new SimpleBus.Device(new PlatformIdentity($"sdhci@{PixelWatch3Driver.WifiBusBase:x}", [SdhciMsmDriver.Compatible]), [], board));
        binding.PublishChild(new PlatformIdentity(PixelWatch3Driver.BusesAddress, [SimpleBusDriver.Compatible]), [], [], buses);

#if INTERRUPT_PROBE
        // The virt machine has frames at that address only with a GICv3: with a GICv2 there
        // is nothing there to read, and nothing is published.
        if (Cosmos.Kernel.Core.ARM64.Cpu.GIC.IsVersion3)
        {
            DeviceResource[] controllerResources =
            [
                DeviceResource.MemoryWindow(VirtDistributorBase, VirtDistributorLength),
                DeviceResource.MemoryWindow(VirtFramesBase, VirtFramesLength),
            ];
            binding.PublishChild(new PlatformIdentity($"interrupt-controller@{VirtDistributorBase:x}", [GicV3ProbeDriver.Compatible]), controllerResources, [], access: null);
        }
#endif
        return ProbeResult.Bound;
    }

#if NETWORK_DIAGNOSTICS
    private static void WriteReport()
    {
        ModelReader? reader = s_reader;
        if (reader is null)
        {
            return;
        }

        s_reader = null;
        for (int waited = 0; waited < ReportMilliseconds && !reader.Ended; waited += LookMilliseconds)
        {
            Thread.Sleep(LookMilliseconds);
        }

        if (!reader.Ended || reader.WasCut)
        {
            Write($"report {(reader.WasCut ? "refused or cut" : "not over")}, {reader.Segments} segments");
            return;
        }

        byte[] taken = reader.Taken;
        string[] lines = Encoding.UTF8.GetString(taken).Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            Write($"report> {lines[i]}");
        }

        Write($"report of {taken.Length} bytes in {reader.Segments} segments, the longest {reader.Longest}");
    }

#endif
    private static void Write(string text)
    {
        Log.WriteString("[WifiBench] ");
        Log.WriteString(text);
        Log.WriteString("\n");
    }
}
