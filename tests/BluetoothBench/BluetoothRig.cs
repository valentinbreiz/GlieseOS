using System;
using System.Collections.Generic;
using GlieseOS.Drivers;
using GlieseOS.Drivers.Bench.Models;
using GlieseOS.Drivers.Bluetooth;
using GlieseOS.Drivers.Qualcomm;
using GlieseOS.Drivers.Serial;

namespace GlieseOS.Tests;

/// <summary>
/// The hardware of the watch's Bluetooth chip as models, and the kernel's own classes over
/// them, put together as the kernel's drivers put them together: the line, then the chip.
/// </summary>
internal sealed class BluetoothRig
{
    /// <summary>The clock votes a watch read at the kernel's start: engine 5's is not among them.</summary>
    public const uint WatchVote = 0x10BE0;

    /// <summary>Votes for other PLLs, made up: whatever is there must stay.</summary>
    public const uint OtherPllVotes = 0x48;

    public const uint Engine = 5;
    public const uint ClearToSendPin = 26;
    public const uint ReadyPin = 27;
    public const uint SendPin = 28;
    public const uint ReceivePin = 29;
    public const uint PowerPin = 94;
    public const uint WakePin = 108;
    public const uint HostWakePin = 25;

    private bool _isTalking;

    public BluetoothRig()
    {
        Clocks = new ClockControllerModel(Ledger, WatchVote, generatorConfig: 0, Engine) { SlaveBusGated = true, PllVoteValue = OtherPllVotes };
        Pins = new PinControllerModel(Ledger, PinControllerModel.SocPinCount);
        Peer = new BluetoothChipModel(Ledger, Pins, PowerPin, WakePin, () => Delay.Total);
        Uart = new UartEngineModel(Ledger, Clocks, Pins, new UartWires(ClearToSendPin, ReadyPin, SendPin, ReceivePin, Function: 1), Peer, () => Delay.Total);
        Peer.HostIsReady = () => Uart.SaysReady;

        SerialDevice device = new("bluetooth", ["brcm,bcm4381-bt"], PowerPin, WakePin, HostWakePin);
        GeniUartBoard board = new(Engine, device, bench: null)
        {
            ClearToSendPin = ClearToSendPin,
            ReadyPin = ReadyPin,
            SendPin = SendPin,
            ReceivePin = ReceivePin,
            PinFunction = 1,
            Topic = DriverTrace.Bluetooth,
        };
        Touches = new FirstTouches(Pins, Log);
        Line = new Sw5100Uart(Uart, Clocks, Touches, board, Delay, Log, TimeOfTalk);
        Chip = new Bcm4381Bluetooth(new SerialAccess(Line, new Sw5100DevicePower(Touches, device)), Delay, Log, () => Delay.Total);
    }

    public BenchLedger Ledger { get; } = new();

    public ClockControllerModel Clocks { get; }

    public PinControllerModel Pins { get; }

    public FirstTouches Touches { get; }

    public BluetoothChipModel Peer { get; }

    public UartEngineModel Uart { get; }

    public FakeDelay Delay { get; } = new();

    /// <summary>How long the processor is held up during each talk of the line with itself, in microseconds.</summary>
    public Queue<uint> HeldUp { get; } = [];

    public ListLog Log { get; } = new();

    public Sw5100Uart Line { get; }

    public Bcm4381Bluetooth Chip { get; }

    /// <summary>
    /// The table an engine of the SoC can have: the first eight clocks of its description,
    /// worked out here from the frequencies alone.
    /// </summary>
    public static (uint Config, uint Multiplier, uint Complement)[] UsualTable()
    {
        (uint Multiplier, uint Divisor)[] fractions = [(384, 15625), (768, 15625), (0, 0), (1536, 15625), (8, 75), (4, 25), (16, 75), (0, 0)];
        (uint Config, uint Multiplier, uint Complement)[] table = new (uint, uint, uint)[fractions.Length];
        for (int i = 0; i < table.Length; i++)
        {
            (uint multiplier, uint divisor) = fractions[i];
            table[i] = divisor != 0 ? (0x2201u, multiplier, 0xFFFF - (divisor - multiplier)) : i == 2 ? (0x0001u, 0u, 0u) : (0x0207u, 0u, 0u);
        }

        return table;
    }

    /// <summary>A firmware made up for the bench: pieces of every length a command can have, and the command that starts it.</summary>
    public static byte[] MadeUpFirmware(out byte[] written)
    {
        List<byte> file = [];
        List<byte> pieces = [];
        for (int i = 0; i < 40; i++)
        {
            int length = i == 0 ? 255 : 5 + (i * 6);
            file.AddRange([0x4C, 0xFC, (byte)length]);
            for (int place = 0; place < length; place++)
            {
                byte value = (byte)((i * 31) + (place * 7) + (place >> 5));
                file.Add(value);
                pieces.Add(value);
            }
        }

        file.AddRange([0x4E, 0xFC, 4, 0xFF, 0xFF, 0xFF, 0xFF]);
        written = pieces.ToArray();
        return file.ToArray();
    }

    /// <summary>The time, which a talk reads as it starts and as it ends.</summary>
    private ulong TimeOfTalk()
    {
        if (_isTalking && HeldUp.TryDequeue(out uint microseconds))
        {
            Delay.Wait(microseconds);
        }

        _isTalking = !_isTalking;
        return Delay.Total;
    }

    /// <summary>Checks the models saw nothing the watch would not forgive.</summary>
    public void CheckClean()
    {
        Check.That(Ledger.Violations.Count == 0, Ledger.Violations.Count == 0 ? "nothing the watch would not forgive" : $"the models refused: {string.Join("; ", Ledger.Violations)}");
    }
}
