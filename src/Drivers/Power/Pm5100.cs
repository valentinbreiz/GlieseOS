using System;
using GlieseOS.Drivers.Spmi;

namespace GlieseOS.Drivers.Power;

/// <summary>
/// The PM5100, the power chip beside the SW5100: it makes the watch's voltages, charges its
/// battery and measures it. The watch's crown is its power key. This reads what it says of
/// both, and writes nothing.
/// <para>
/// The chip gives no percentage. Its gauge measures the battery's voltage and the current
/// through it by itself, once the watch's firmware has turned it on.
/// </para>
/// </summary>
internal sealed class Pm5100
{
    /// <summary>Where the chip says what it is: two numbers of its revision, its maker's kind of chip, and which one.</summary>
    private const ushort Identity = 0x0102;
    private const byte PowerChipKind = 0x51;

    // The gauge.
    private const ushort GaugeStatus = 0x4F08;
    private const ushort GaugeSwitch = 0x4F46;
    private const ushort GaugeAtPowerOn = 0x4F70;
    private const ushort GaugeLastBurst = 0x4FA0;

    /// <summary>In a measure of the gauge: the voltage first, the current after another voltage.</summary>
    private const int MeasureBytes = 6;
    private const int CurrentPlace = 4;

    // The charger.
    private const ushort ChargerStateRegister = 0x2606;
    private const ushort ChargerPowerPath = 0x270B;
    private const ushort ChargerTemperature = 0x280C;
    private const ushort ChargerInput = 0x2910;

    // The keys: which kind of block they are on, and whether each is pressed now. On the third
    // generation of it, which has two kinds, the power key is the highest bit.
    private const ushort KeysKind = 0x1305;
    private const ushort KeysNow = 0x1310;
    private const byte ThirdGenerationFirmware = 0x08;
    private const byte ThirdGenerationSystem = 0x09;
    private const byte PowerKey = 1 << 7;

    /// <summary>
    /// Where the watch's own system notes which battery it found, as its resistor in kilohms, in
    /// a memory of the chip that lasts as long as the battery does. Measuring the resistor would
    /// take a write.
    /// </summary>
    private const ushort BatteryNote = 0x7745;

    private readonly SpmiAccess _chip;
    private readonly IDriverLog _log;

    public Pm5100(SpmiAccess chip, IDriverLog log)
    {
        _chip = chip;
        _log = log;
    }

    /// <summary>What the chip says it is: the kind of chip, which one, and its revision.</summary>
    public byte Kind { get; private set; }
    public byte Model { get; private set; }
    public byte MajorRevision { get; private set; }
    public byte MinorRevision { get; private set; }

    /// <summary>The battery's resistor in kilohms, by the watch's own system; 0 when it noted none.</summary>
    public int BatteryKilohms { get; private set; }

    /// <summary>Whether the chip says when the crown is pressed, in the way this reads.</summary>
    public bool HasCrownKey { get; private set; }

    /// <summary>The power chip of the machine the kernel runs on, null on one without.</summary>
    public static Pm5100? Current { get; private set; }

    /// <summary>Makes a chip the machine's, or takes it away with null.</summary>
    public static void Use(Pm5100? chip)
    {
        Current = chip;
    }

    /// <summary>Asks the chip what it is, and reads the battery once for the log.</summary>
    /// <returns>Null when it is a power chip; else why it is not taken for one.</returns>
    public string? Start()
    {
        _log.Stage("pm: asking the chip what it is");
        Span<byte> identity = stackalloc byte[4];
        SpmiStatus status = _chip.Read(Identity, identity);
        if (status != SpmiStatus.Done)
        {
            return $"no identity ({status})";
        }

        MinorRevision = identity[0];
        MajorRevision = identity[1];
        Kind = identity[2];
        Model = identity[3];
        _log.Stage($"pm: chip {Kind:X} {Model:X}, revision {MajorRevision}.{MinorRevision}");
        if (Kind != PowerChipKind)
        {
            return $"not a power chip ({Kind:X})";
        }

        _log.Stage("pm: reading the gauge");
        BatteryReading reading = Read();
        _log.Stage($"pm: gauge {reading.Status1:X} {reading.Status2:X} {reading.Status3:X}, switch {reading.Switch:X}");
        _log.Stage($"pm: {reading.Voltage:X} {(ushort)reading.Current:X}, {reading.Millivolts} mV");
        if (reading.Lost.Length != 0)
        {
            _log.Stage($"pm: lost {reading.Lost}");
        }

        string lost = string.Empty;
        Span<byte> note = stackalloc byte[2];
        Take(BatteryNote, note, ref lost);
        BatteryKilohms = Word(note, 0);
        _log.Stage($"pm: battery of {BatteryKilohms} kOhm{(lost.Length == 0 ? string.Empty : $", lost {lost}")}");

        lost = string.Empty;
        byte kind = Take(KeysKind, ref lost);
        HasCrownKey = kind is ThirdGenerationFirmware or ThirdGenerationSystem;
        _log.Stage($"pm: keys of kind {kind:X}{(lost.Length == 0 ? string.Empty : $", lost {lost}")}");
        return null;
    }

    /// <summary>
    /// Reads whether the crown is pressed now. Thread context, by whoever reads the battery:
    /// the chip's bus takes one caller at a time.
    /// </summary>
    public SpmiStatus ReadCrownKey(out bool pressed)
    {
        Span<byte> keys = stackalloc byte[1];
        keys[0] = 0;
        SpmiStatus status = _chip.Read(KeysNow, keys);
        pressed = status == SpmiStatus.Done && (keys[0] & PowerKey) != 0;
        return status;
    }

    /// <summary>
    /// Reads the battery as it is now. What the chip does not let read is 0, and named in
    /// <see cref="BatteryReading.Lost"/>: the rest is still good. Thread context, one caller
    /// at a time.
    /// </summary>
    public BatteryReading Read()
    {
        string lost = string.Empty;
        Span<byte> status = stackalloc byte[3];
        Span<byte> last = stackalloc byte[MeasureBytes];
        Span<byte> powerOn = stackalloc byte[MeasureBytes];
        Take(GaugeStatus, status, ref lost);
        Take(GaugeLastBurst, last, ref lost);
        Take(GaugeAtPowerOn, powerOn, ref lost);
        return new BatteryReading
        {
            Status1 = status[0],
            Status2 = status[1],
            Status3 = status[2],
            Voltage = Word(last, 0),
            Current = (short)Word(last, CurrentPlace),
            VoltageAtPowerOn = Word(powerOn, 0),
            CurrentAtPowerOn = (short)Word(powerOn, CurrentPlace),
            Switch = Take(GaugeSwitch, ref lost),
            Charger = Take(ChargerStateRegister, ref lost),
            PowerPath = Take(ChargerPowerPath, ref lost),
            Temperature = Take(ChargerTemperature, ref lost),
            Input = Take(ChargerInput, ref lost),
            Lost = lost,
        };
    }

    private byte Take(ushort address, ref string lost)
    {
        Span<byte> read = stackalloc byte[1];
        Take(address, read, ref lost);
        return read[0];
    }

    /// <summary>Reads registers, or leaves zeros and adds the first one's address and why to what was lost.</summary>
    private void Take(ushort address, Span<byte> read, ref string lost)
    {
        read.Clear();
        SpmiStatus status = _chip.Read(address, read);
        if (status != SpmiStatus.Done)
        {
            lost += $"{(lost.Length == 0 ? string.Empty : ", ")}{address:X4} {status}";
        }
    }

    /// <summary>Two bytes of a measure, the lowest first.</summary>
    private static ushort Word(ReadOnlySpan<byte> bytes, int place)
    {
        return (ushort)(bytes[place] | (bytes[place + 1] << 8));
    }
}
