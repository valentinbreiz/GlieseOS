using System;
using Cosmos.Kernel.HAL.DriverKit;
using Cosmos.Kernel.HAL.DriverKit.Buses.Platform;
using Cosmos.Kernel.HAL.DriverKit.Buses.Synthetic;
using GlieseOS.Drivers.Bench.Models;
using GlieseOS.Drivers.I2c;
using GlieseOS.Drivers.Machine;
using GlieseOS.Drivers.Qualcomm;
using GlieseOS.Drivers.Rotary;
using GlieseOS.Drivers.Touch;

namespace GlieseOS.Drivers.Bench;

/// <summary>
/// The description of a machine that is not one: the watch's touch bus with models in the
/// place of its registers, a scripted finger on its controller and a crown that turns. It publishes the node the
/// watch's own description publishes, so the drivers of the bus and of the controller, the
/// pointer and the shell all run as on the watch, in a virtual machine. Only a kernel built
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

    /// <summary>Publishes the touch bus over the models. Thread context.</summary>
    public override ProbeResult Probe(DeviceBinding binding)
    {
        BenchLedger ledger = new();
        // The slave bus clock gated by the hardware, as on that watch.
        ClockControllerModel clocks = new(ledger, FirmwareVote, generatorConfig: 0) { SlaveBusGated = true };
        PinControllerModel pins = new(ledger);
        CrownSensorModel crown = new();
        ScriptedTouch finger = new(new TouchControllerModel(), crown, ledger);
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
            PixelWatch3Driver.TouchBusDataPin,
            PixelWatch3Driver.TouchBusClockPin,
            PixelWatch3Driver.TouchBusPinFunction,
            devices,
            new BenchRegisters(engine, clocks, pins));

        // No memory window: the bus's driver takes its registers from the board's bench.
        binding.PublishChild(new PlatformIdentity($"i2c@{PixelWatch3Driver.TouchBusBase:x}", [GeniI2cDriver.Compatible]), [], [], board);
        return ProbeResult.Bound;
    }
}
