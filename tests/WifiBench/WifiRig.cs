using System;
using System.Text;
using GlieseOS.Drivers.Bench.Models;
using GlieseOS.Drivers.Qualcomm;
using GlieseOS.Drivers.Wifi;

namespace GlieseOS.Tests;

/// <summary>
/// The watch's WiFi hardware as models, and the kernel's own classes over them, put together
/// as the kernel's drivers put them together: the bus with its card, then the chip behind it.
/// </summary>
internal sealed class WifiRig
{
    public const uint ClockPin = 79;
    public const uint CommandPin = 78;
    public const uint PinFunction = 1;
    public const uint PowerPin = 33;
    public const uint WakePin = 42;
    public const uint HostWakePin = 8;

    /// <summary>The lengths of the bench's firmware and of its regulatory table: the table's is the one Wear OS ships, seven pieces with a short last one.</summary>
    public const int ImageLength = 300001;
    public const int RegulatoryLength = 8659;

    /// <summary>The settings the bench's firmware is given, as a file: lines ended the way Windows ends them, comments, an empty line, and a last line with no end.</summary>
    public const string SettingsFile = "# bench settings\r\nsromrev=11\r\nboardtype=0x0a32  # the board\r\n\r\nmacaddr=00:90:4c:c5:15:39\r\nccode=0\r\nxtalfreq=59970";

    public static readonly uint[] DataPins = [74, 75, 76, 77];

    /// <summary>The settings as a firmware finds them.</summary>
    public static readonly string[] Settings = ["sromrev=11", "boardtype=0x0a32  ", "macaddr=00:90:4c:c5:15:39", "ccode=0", "xtalfreq=59970"];

    /// <param name="withChip">False for a bus with nothing soldered on it.</param>
    /// <param name="clock">A count that goes on by itself, for what a join draws; none unless told.</param>
    public WifiRig(bool withChip = true, Func<long>? clock = null)
    {
        Clocks = new SdccClockModel(Ledger);
        Pins = new PinControllerModel(Ledger, PinControllerModel.SocPinCount);
        Chip = new WifiChipModel(Ledger, Pins, PowerPin, () => Delay.Total);
        Controller = new SdControllerModel(Ledger, Clocks, Pins, withChip ? Chip : null, ClockPin, CommandPin, DataPins, PinFunction);

        SdhciMsmBoard board = new(ClockPin, CommandPin, DataPins, PinFunction, PowerPin, WakePin, HostWakePin, bench: null);
        Bus = new Sw5100SdioBus(Controller, Clocks, Pins, board, Delay, Log);
        Wifi = new Bcm4381(Bus.Card, Delay, Log, clock);
    }

    public BenchLedger Ledger { get; } = new();

    public SdccClockModel Clocks { get; }

    public PinControllerModel Pins { get; }

    public WifiChipModel Chip { get; }

    public SdControllerModel Controller { get; }

    public FakeDelay Delay { get; } = new();

    public ListLog Log { get; } = new();

    public Sw5100SdioBus Bus { get; }

    public Bcm4381 Wifi { get; }

    /// <summary>A rig whose bus started and whose card was found.</summary>
    /// <param name="before">What is set on the models before anything starts: what a chip has from the moment it is turned on.</param>
    public static WifiRig Started(Action<WifiRig>? before = null)
    {
        WifiRig rig = new();
        before?.Invoke(rig);
        Check.Null(rig.Bus.Start(), "the bus starts and the card is found");
        return rig;
    }

    /// <summary>A rig whose chip was found and read: what a firmware is given to.</summary>
    /// <param name="before">What is set on the models before anything starts.</param>
    public static WifiRig Found(Action<WifiRig>? before = null)
    {
        WifiRig rig = Started(before);
        Check.Null(rig.Wifi.Start(), "the chip is the watch's");
        return rig;
    }

    /// <summary>A firmware made up for the bench: bytes that follow no pattern a shift or a lost block would keep, and the bench's settings and table.</summary>
    public static WifiFirmware Firmware(int imageLength = ImageLength, string settings = SettingsFile, int regulatoryLength = RegulatoryLength)
    {
        return new WifiFirmware(Bytes(imageLength, 0x1234567), Encoding.ASCII.GetBytes(settings), Bytes(regulatoryLength, 0x7654321));
    }

    /// <summary>Bytes from a seed: the same ones each time, none of them 0 in the first four.</summary>
    public static byte[] Bytes(int length, uint seed)
    {
        byte[] bytes = new byte[length];
        uint state = seed;
        for (int i = 0; i < length; i++)
        {
            state = (state * 1664525) + 1013904223;
            bytes[i] = (byte)(state >> 24);
            if (i < 4 && bytes[i] == 0)
            {
                bytes[i] = 0xA5;
            }
        }

        return bytes;
    }

    /// <summary>Checks the models saw nothing the watch would not forgive, and that nothing raises an interrupt.</summary>
    public void CheckClean()
    {
        Check.That(Ledger.Violations.Count == 0, Ledger.Violations.Count == 0 ? "nothing the watch would not forgive" : $"the models refused: {string.Join("; ", Ledger.Violations)}");
        Check.That(!Controller.RaisesInterrupts, "the controller raises no interrupt, which nothing would handle");
        Check.That(!Clocks.GeneratorForced, "the clock generator is not left on by force");
    }
}
