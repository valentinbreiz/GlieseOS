using System;
using System.Diagnostics;
using Cosmos.Kernel.HAL.DriverKit;
using Cosmos.Kernel.HAL.DriverKit.Buses.Platform;
using Cosmos.Kernel.HAL.DriverKit.Buses.Synthetic;
using Cosmos.Kernel.System.Diagnostics;
using GlieseOS.Drivers.Bench.Models;
using GlieseOS.Drivers.Haptics;
using GlieseOS.Drivers.I2c;
using GlieseOS.Drivers.Machine;
using GlieseOS.Drivers.Power;
using GlieseOS.Drivers.Qualcomm;
using GlieseOS.Drivers.Rotary;
using GlieseOS.Drivers.Rpm;
using GlieseOS.Drivers.Spmi;
using GlieseOS.Drivers.Touch;

namespace GlieseOS.Drivers.Bench;

/// <summary>
/// The description of a machine that is not one: the watch's touch bus with models in the
/// place of its registers, a scripted finger on its controller and a crown that turns before a
/// sensor whose laser is off until the RPM, a model too, is asked for its voltage, and the chip of
/// the vibrator on its own bus, stopped until the power chip's pin lets it go, and the
/// Bluetooth chip at the end of its serial line, which speaks in the machine's own time and has a
/// phone come that was written down (<see cref="LinkSession"/>). It publishes
/// the nodes the watch's own description publishes, in the same order, so the drivers of the
/// buses and of what is on them, the pointer and the shell all run as on the watch, in a virtual machine. Only a kernel built
/// with <c>-p:TouchBench=true</c> has it, and only a device tree that names the bench starts it.
/// </summary>
[Driver]
internal sealed class TouchBenchDriver : Driver
{
    /// <summary>What the root of the bench's device tree says it is.</summary>
    public const string Compatible = "glieseos,touch-bench";

    /// <summary>The key of the bench's node on the synthetic bus.</summary>
    public const string Key = "touch-bench";

    /// <summary>The clock votes the models start with: what a watch's firmware left, every clock of the bus among them.</summary>
    private const uint FirmwareVote = 0x10BE0;

    private readonly DeviceMatch[] _matches = [SyntheticMatch.Key(Key)];

    /// <inheritdoc/>
    public override string Name => nameof(TouchBenchDriver);

    /// <inheritdoc/>
    public override ReadOnlySpan<DeviceMatch> Matches => _matches;

    /// <summary>Publishes the lines of the power chip, the RPM and the touch bus over the models. Thread context.</summary>
    public override ProbeResult Probe(DeviceBinding binding)
    {
        BenchLedger ledger = new();
        // The slave bus clock gated by the hardware, as on that watch.
        ClockControllerModel clocks = new(ledger, FirmwareVote, generatorConfig: 0) { SlaveBusGated = true };
        PinControllerModel pins = new(ledger);
        PowerLinesModel lines = new(ledger);
        CrownSensorModel crown = new() { Supply = lines };
        PowerChipModel chip = new(ledger);
        VibratorChipModel vibrator = new(ledger) { IsLetGo = () => chip.PinIsHigh, HasVoltage = () => lines.VibratorIsOn };
        chip.Changed = vibrator.Look;
        chip.ReasonWritten = static reason => Log.WriteString($"[TouchBench] restart reason {reason:X2}\n");
        ScriptedTouch finger = new(new TouchControllerModel(), crown, chip, vibrator, ledger);
        SerialEngineModel engine = new(
            ledger,
            clocks,
            pins,
            PixelWatch3Driver.TouchBusDataPin,
            PixelWatch3Driver.TouchBusClockPin,
            PixelWatch3Driver.TouchBusPinFunction,
            [finger, crown]);

        I2cDevice[] devices =
        [
            new I2cDevice(Nt38350.ChipAddress, [Nt38350Driver.Compatible]),
            new I2cDevice(Pat9126.Address, [Pat9126Driver.Compatible]),
        ];
        GeniI2cBoard board = new(
            PixelWatch3Driver.TouchBusEngine,
            PixelWatch3Driver.TouchBusDataPin,
            PixelWatch3Driver.TouchBusClockPin,
            PixelWatch3Driver.TouchBusPinFunction,
            devices,
            new BenchRegisters(engine, clocks, pins));

        ClockControllerModel vibratorClocks = new(ledger, FirmwareVote, generatorConfig: 0, PixelWatch3Driver.VibratorBusEngine) { SlaveBusGated = true };
        SerialEngineModel vibratorEngine = new(
            ledger,
            vibratorClocks,
            pins,
            PixelWatch3Driver.VibratorBusDataPin,
            PixelWatch3Driver.VibratorBusClockPin,
            PixelWatch3Driver.VibratorBusPinFunction,
            [vibrator]);
        GeniI2cBoard vibratorBoard = new(
            PixelWatch3Driver.VibratorBusEngine,
            PixelWatch3Driver.VibratorBusDataPin,
            PixelWatch3Driver.VibratorBusClockPin,
            PixelWatch3Driver.VibratorBusPinFunction,
            [new I2cDevice(Cs40l26.Address, [Cs40l26Driver.Compatible])],
            new BenchRegisters(vibratorEngine, vibratorClocks, pins))
        {
            Topic = DriverTrace.Vibrator,
        };

        // The line has clocks and pins of its own: its engine's, and the SoC's last pins.
        long start = Stopwatch.GetTimestamp();
        Func<double> now = () => Stopwatch.GetElapsedTime(start).TotalMicroseconds;
        ClockControllerModel lineClocks = new(ledger, FirmwareVote, generatorConfig: 0, PixelWatch3Driver.BluetoothLineEngine) { SlaveBusGated = true };
        PinControllerModel linePins = new(ledger, PinControllerModel.SocPinCount);
        BluetoothChipModel bluetooth = new(ledger, linePins, PixelWatch3Driver.BluetoothPowerPin, PixelWatch3Driver.BluetoothWakePin, now);
        LinkSession session = new(EmbeddedFiles.ReadText("Bench/session.txt")) { PhoneMayCome = () => finger.PhoneIsNear };
        bluetooth.Session = session;
        finger.Session = session;
        finger.Bluetooth = bluetooth;
        UartWires wires = new(
            PixelWatch3Driver.BluetoothClearToSendPin,
            PixelWatch3Driver.BluetoothReadyPin,
            PixelWatch3Driver.BluetoothSendPin,
            PixelWatch3Driver.BluetoothReceivePin,
            PixelWatch3Driver.BluetoothPinFunction);
        UartEngineModel lineEngine = new(ledger, lineClocks, linePins, wires, bluetooth, now);
        bluetooth.HostIsReady = () => lineEngine.SaysReady;
        GeniUartBoard line = PixelWatch3Driver.BluetoothLine(new BenchRegisters(lineEngine, lineClocks, linePins));

        SpmiArbiterBoard power = new(
            PixelWatch3Driver.PowerBusEnvironment,
            [new SpmiDevice(PixelWatch3Driver.PowerChip, [Pm5100Driver.Compatible]), new SpmiDevice(PixelWatch3Driver.PowerChipLines, [Pm5100LinesDriver.Compatible])],
            new SpmiArbiterModel(ledger, chip, PixelWatch3Driver.PowerBusEnvironment, lines))
        {
            Writable = PixelWatch3Driver.PowerBusWritable,
        };
        binding.PublishChild(new PlatformIdentity($"spmi@{PixelWatch3Driver.PowerBusBase:x}", [SpmiArbiterDriver.Compatible]), [], [], power);

        RpmBoard rpm = new(PixelWatch3Supplies.All, new RpmModel(ledger, lines, PixelWatch3Supplies.All));
        binding.PublishChild(new PlatformIdentity($"rpm@{PixelWatch3Driver.RpmMemoryBase:x}", [RpmDriver.Compatible]), [], [], rpm);

        // No memory window: the bus's driver takes its registers from the board's bench.
        SimpleBus buses = new(
            new SimpleBus.Device(new PlatformIdentity($"i2c@{PixelWatch3Driver.TouchBusBase:x}", [GeniI2cDriver.Compatible]), [], board),
            new SimpleBus.Device(new PlatformIdentity($"i2c@{PixelWatch3Driver.VibratorBusBase:x}", [GeniI2cDriver.Compatible]), [], vibratorBoard),
            new SimpleBus.Device(new PlatformIdentity($"serial@{PixelWatch3Driver.BluetoothLineBase:x}", [GeniUartDriver.Compatible]), [], line));
        binding.PublishChild(new PlatformIdentity(PixelWatch3Driver.BusesAddress, [SimpleBusDriver.Compatible]), [], [], buses);
        return ProbeResult.Bound;
    }
}
