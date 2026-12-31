using System;
using Cosmos.Kernel.HAL.DriverKit;
using Cosmos.Kernel.HAL.DriverKit.Buses.Platform;
using Cosmos.Kernel.HAL.DriverKit.Buses.Synthetic;
using Cosmos.Kernel.HAL.DriverKit.Resources;
using GlieseOS.Drivers.Bluetooth;
using GlieseOS.Drivers.Haptics;
using GlieseOS.Drivers.I2c;
using GlieseOS.Drivers.Power;
using GlieseOS.Drivers.Qualcomm;
using GlieseOS.Drivers.Rotary;
using GlieseOS.Drivers.Rpm;
using GlieseOS.Drivers.Serial;
using GlieseOS.Drivers.Spmi;
using GlieseOS.Drivers.Touch;
#if INTERRUPT_PROBE
using GlieseOS.Drivers.Interrupts;
#endif

namespace GlieseOS.Drivers.Machine;

/// <summary>
/// The description of the Pixel Watch 3 for Cosmos's driver kit: the devices of its SoC that
/// nothing enumerates, published as platform nodes for their drivers to bind.
/// <para>
/// Cosmos 3.0.109 lets a kernel publish no platform node and publishes none from a device
/// tree but a PCI host and virtio devices. So the kernel publishes one synthetic node for the
/// machine (<see cref="MachineDevices"/>), this driver binds it, and the devices are its
/// children, named and matched as a device tree would have them. The day Cosmos publishes a
/// tree's nodes, the tree takes this class's place and the drivers below stay as they are.
/// </para>
/// </summary>
[Driver]
internal sealed class PixelWatch3Driver : Driver
{
    /// <summary>What the root of the watch's device tree says it is.</summary>
    public const string Compatible = "google,pixel-watch-3";

    /// <summary>The key of the machine's node on the synthetic bus.</summary>
    public const string Key = "pixel-watch-3";

    /// <summary>Serial engine 1 of the SoC's first QUP wrapper, the I2C bus of the touch controller and of the crown's sensor.</summary>
    public const ulong TouchBusBase = 0x04A84000;
    private const ulong TouchBusLength = 0x4000;
    public const uint TouchBusEngine = 1;

    /// <summary>Serial engine 0 of the same wrapper, the I2C bus of the vibrator's chip, which is alone on it.</summary>
    public const ulong VibratorBusBase = 0x04A80000;
    private const ulong VibratorBusLength = 0x4000;
    public const uint VibratorBusEngine = 0;

    /// <summary>The SoC's clock controller, up to the processor's vote registers.</summary>
    private const ulong ClockControllerBase = 0x01400000;
    private const ulong ClockControllerLength = 0x80000;

    /// <summary>The SoC's pin controller: its first sixteen pins, which hold the two of each of these buses.</summary>
    private const ulong PinControllerBase = 0x00500000;
    private const ulong PinControllerLength = 0x10000;

    /// <summary>The pins of the touch controller's bus, and the engine's place among their functions.</summary>
    public const uint TouchBusDataPin = 10;
    public const uint TouchBusClockPin = 11;
    public const uint TouchBusPinFunction = 1;

    /// <summary>Those of the vibrator's bus.</summary>
    public const uint VibratorBusDataPin = 4;
    public const uint VibratorBusClockPin = 5;
    public const uint VibratorBusPinFunction = 1;

    /// <summary>The SoC's second SD controller, the bus of the WiFi chip.</summary>
    public const ulong WifiBusBase = 0x04784000;
    private const ulong WifiBusLength = 0x1000;

    /// <summary>The pin controller again, up to the last pin of that bus.</summary>
    private const ulong WifiPinControllerLength = 0x50000;

    /// <summary>The pins of the WiFi chip's bus, and the controller's place among their functions.</summary>
    public const uint WifiBusClockPin = 79;
    public const uint WifiBusCommandPin = 78;
    public const uint WifiBusPinFunction = 1;

    /// <summary>The pin that turns the WiFi chip on, the one that wakes it, and the one it wakes the processor with.</summary>
    public const uint WifiPowerPin = 33;
    public const uint WifiWakePin = 42;
    public const uint WifiHostWakePin = 8;

    /// <summary>Serial engine 5 of the first QUP wrapper, the serial line of the radio chip's Bluetooth half.</summary>
    public const ulong BluetoothLineBase = 0x04A94000;
    private const ulong BluetoothLineLength = 0x4000;
    public const uint BluetoothLineEngine = 5;

    /// <summary>The whole pin controller: the chip is kept awake with one of the SoC's last pins.</summary>
    private const ulong BluetoothPinControllerLength = 0x70000;

    /// <summary>The pins of that line, and the engine's place among their functions.</summary>
    public const uint BluetoothClearToSendPin = 26;
    public const uint BluetoothReadyPin = 27;
    public const uint BluetoothSendPin = 28;
    public const uint BluetoothReceivePin = 29;
    public const uint BluetoothPinFunction = 1;

    /// <summary>The pin that turns that half of the chip on, the one that keeps it awake, and the one it wakes the processor with.</summary>
    public const uint BluetoothPowerPin = 94;
    public const uint BluetoothWakePin = 108;
    public const uint BluetoothHostWakePin = 25;

    /// <summary>
    /// The arbiter of the SoC's SPMI bus, the bus of the power chip: its core, the channels
    /// that observe as far as those of the processor go, its configuration as far as the table
    /// of who owns a channel, and the channels that write, 64 KiB for each of 512.
    /// </summary>
    public const ulong PowerBusBase = 0x01C40000;
    private const ulong PowerBusLength = 0x1100;
    private const ulong PowerBusChannelsBase = 0x03E00000;
    private const ulong PowerBusChannelsLength = 0x10000;
    private const ulong PowerBusConfigurationBase = 0x01C0A000;
    private const ulong PowerBusConfigurationLength = 0x1000;
    private const ulong PowerBusWritersBase = 0x01E00000;
    private const ulong PowerBusWritersLength = 0x2000000;

    /// <summary>The number that arbiter knows the processor by, and those of the power chip's two halves on the bus: the second has its low-dropout lines.</summary>
    public const uint PowerBusEnvironment = 0;
    public const byte PowerChip = 0;
    public const byte PowerChipLines = 1;

    /// <summary>The power chip's peripherals the kernel writes to: pin 13, which lets the vibrator's chip run, the memory that has the reason of a restart, and no other.</summary>
    public static ushort[] PowerBusWritable => [0x094, 0x071];

    /// <summary>The memory the processor shares with the RPM, and the register it rings at the RPM's door with.</summary>
    public const ulong RpmMemoryBase = 0x045F0000;
    private const ulong RpmDoorbellBase = 0x0F111000;
    private const ulong RpmDoorbellLength = 0x1000;

    /// <summary>The address of the node the buses start behind.</summary>
    public const string BusesAddress = "soc@0";

#if INTERRUPT_PROBE
    /// <summary>
    /// The SoC's interrupt controller, a GICv3: its distributor, then the frames of its four
    /// processors, two pages of 64 KiB each. The watch's own device tree, the tables of its
    /// boot firmware and that firmware's own settings give the same two addresses.
    /// </summary>
    public const ulong InterruptControllerBase = 0x0F200000;
    private const ulong InterruptControllerLength = 0x10000;
    private const ulong InterruptFramesBase = 0x0F300000;
    private const ulong InterruptFramesLength = 0x80000;
#endif

    private readonly DeviceMatch[] _matches = [SyntheticMatch.Key(Key)];

    /// <summary>The pins of the four data lines of the WiFi chip's bus, line 0 first.</summary>
    public static uint[] WifiBusDataPins => [74, 75, 76, 77];

    /// <summary>The radio chip's Bluetooth half, at the end of its serial line.</summary>
    public static SerialDevice BluetoothChip => new("bluetooth", [Bcm4381BluetoothDriver.Compatible], BluetoothPowerPin, BluetoothWakePin, BluetoothHostWakePin);

    /// <summary>The serial line of that chip.</summary>
    /// <param name="bench">The registers of a bench, null on the watch.</param>
    public static GeniUartBoard BluetoothLine(IRegisterProvider? bench)
    {
        return new GeniUartBoard(BluetoothLineEngine, BluetoothChip, bench)
        {
            ClearToSendPin = BluetoothClearToSendPin,
            ReadyPin = BluetoothReadyPin,
            SendPin = BluetoothSendPin,
            ReceivePin = BluetoothReceivePin,
            PinFunction = BluetoothPinFunction,
            Topic = DriverTrace.Bluetooth,
        };
    }

    /// <inheritdoc/>
    public override string Name => nameof(PixelWatch3Driver);

    /// <inheritdoc/>
    public override ReadOnlySpan<DeviceMatch> Matches => _matches;

    /// <summary>
    /// Publishes the watch's devices. Cosmos offers nodes to drivers in the order they are
    /// published, those of a bus after every node that was there before it. So the power chip
    /// is read, then the voltages are turned on, then the buses behind them start: those are
    /// published by a node of their own (<see cref="SimpleBus"/>), which is what puts them
    /// after the voltages. Thread context.
    /// </summary>
    public override ProbeResult Probe(DeviceBinding binding)
    {
        // The resources in the order SpmiArbiterDriver reads them: the core, the channels, the configuration, the channels that write.
        DeviceResource[] powerResources =
        [
            DeviceResource.MemoryWindow(PowerBusBase, PowerBusLength),
            DeviceResource.MemoryWindow(PowerBusChannelsBase, PowerBusChannelsLength),
            DeviceResource.MemoryWindow(PowerBusConfigurationBase, PowerBusConfigurationLength),
            DeviceResource.MemoryWindow(PowerBusWritersBase, PowerBusWritersLength),
        ];
        SpmiDevice[] powerDevices =
        [
            new SpmiDevice(PowerChip, [Pm5100Driver.Compatible]),
            new SpmiDevice(PowerChipLines, [Pm5100LinesDriver.Compatible]),
        ];
        SpmiArbiterBoard power = new(PowerBusEnvironment, powerDevices, bench: null) { Writable = PowerBusWritable };
        binding.PublishChild(new PlatformIdentity($"spmi@{PowerBusBase:x}", [SpmiArbiterDriver.Compatible]), powerResources, [], power);

        // The resources in the order RpmDriver reads them: the shared memory, the doorbell.
        DeviceResource[] rpmResources =
        [
            DeviceResource.MemoryWindow(RpmMemoryBase, RpmLink.MemoryBytes),
            DeviceResource.MemoryWindow(RpmDoorbellBase, RpmDoorbellLength),
        ];
        RpmBoard rpm = new(PixelWatch3Supplies.All, bench: null);
        binding.PublishChild(new PlatformIdentity($"rpm@{RpmMemoryBase:x}", [RpmDriver.Compatible]), rpmResources, [], rpm);

        // The resources in the order GeniI2cDriver reads them: the engine, the clocks, the pins.
        DeviceResource[] resources =
        [
            DeviceResource.MemoryWindow(TouchBusBase, TouchBusLength),
            DeviceResource.MemoryWindow(ClockControllerBase, ClockControllerLength),
            DeviceResource.MemoryWindow(PinControllerBase, PinControllerLength),
        ];
        I2cDevice[] devices =
        [
            new I2cDevice(Nt38350.ChipAddress, [Nt38350Driver.Compatible]),
            new I2cDevice(Pat9126.Address, [Pat9126Driver.Compatible]),
        ];
        GeniI2cBoard board = new(TouchBusEngine, TouchBusDataPin, TouchBusClockPin, TouchBusPinFunction, devices, bench: null);

        // The same three, for the vibrator's.
        DeviceResource[] vibratorResources =
        [
            DeviceResource.MemoryWindow(VibratorBusBase, VibratorBusLength),
            DeviceResource.MemoryWindow(ClockControllerBase, ClockControllerLength),
            DeviceResource.MemoryWindow(PinControllerBase, PinControllerLength),
        ];
        GeniI2cBoard vibrator = new(VibratorBusEngine, VibratorBusDataPin, VibratorBusClockPin, VibratorBusPinFunction, [new I2cDevice(Cs40l26.Address, [Cs40l26Driver.Compatible])], bench: null)
        {
            Topic = DriverTrace.Vibrator,
        };

        // The resources in the order SdhciMsmDriver reads them: the controller, the clocks, the pins.
        DeviceResource[] wifiResources =
        [
            DeviceResource.MemoryWindow(WifiBusBase, WifiBusLength),
            DeviceResource.MemoryWindow(ClockControllerBase, ClockControllerLength),
            DeviceResource.MemoryWindow(PinControllerBase, WifiPinControllerLength),
        ];
        SdhciMsmBoard wifi = new(WifiBusClockPin, WifiBusCommandPin, WifiBusDataPins, WifiBusPinFunction, WifiPowerPin, WifiWakePin, WifiHostWakePin, bench: null)
        {
            SupplyLine = PixelWatch3Supplies.WifiBus.Line,
        };

        // The same three again, for the Bluetooth chip's line. It comes after the other buses, and the chip after what is on them.
        DeviceResource[] bluetoothResources =
        [
            DeviceResource.MemoryWindow(BluetoothLineBase, BluetoothLineLength),
            DeviceResource.MemoryWindow(ClockControllerBase, ClockControllerLength),
            DeviceResource.MemoryWindow(PinControllerBase, BluetoothPinControllerLength),
        ];
        SimpleBus buses = new(
            new SimpleBus.Device(new PlatformIdentity($"i2c@{TouchBusBase:x}", [GeniI2cDriver.Compatible]), resources, board),
            new SimpleBus.Device(new PlatformIdentity($"sdhci@{WifiBusBase:x}", [SdhciMsmDriver.Compatible]), wifiResources, wifi),
            new SimpleBus.Device(new PlatformIdentity($"i2c@{VibratorBusBase:x}", [GeniI2cDriver.Compatible]), vibratorResources, vibrator),
            new SimpleBus.Device(new PlatformIdentity($"serial@{BluetoothLineBase:x}", [GeniUartDriver.Compatible]), bluetoothResources, BluetoothLine(bench: null)));
        binding.PublishChild(new PlatformIdentity(BusesAddress, [SimpleBusDriver.Compatible]), [], [], buses);

#if INTERRUPT_PROBE
        // Last: every driver that is known to start has started by the time the controller,
        // which no kernel of this kind has read on the watch, is read.
        DeviceResource[] controllerResources =
        [
            DeviceResource.MemoryWindow(InterruptControllerBase, InterruptControllerLength),
            DeviceResource.MemoryWindow(InterruptFramesBase, InterruptFramesLength),
        ];
        binding.PublishChild(new PlatformIdentity($"interrupt-controller@{InterruptControllerBase:x}", [GicV3ProbeDriver.Compatible]), controllerResources, [], access: null);
#endif
        return ProbeResult.Bound;
    }
}
