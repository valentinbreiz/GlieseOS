using System;
using GlieseOS.Drivers.I2c;

namespace GlieseOS.Drivers.Touch;

/// <summary>
/// The Novatek NT38350, the touch controller in the Pixel Watch 3's panel, over its I2C bus.
/// It runs a firmware of its own from its flash: nothing is loaded into it, and it has no
/// reset line. It answers at two addresses, one for the chip and one for the firmware.
/// <para>
/// A register of the firmware is one byte inside a page, and the page is chosen by a write
/// of its own. The page of the reports is left chosen, so a report is one transfer.
/// </para>
/// </summary>
internal sealed class Nt38350
{
    /// <summary>The address that takes the chip's commands, and the firmware's.</summary>
    public const byte ChipAddress = 0x62;
    public const byte FirmwareAddress = 0x01;

    /// <summary>The page the firmware reports in, and its registers.</summary>
    private const uint EventPage = 0x20000;
    private const byte ReportRegister = 0x00;
    private const byte ResetStateRegister = 0x60;
    private const byte FirmwareInfoRegister = 0x78;

    /// <summary>What chooses a page: this byte, then bits 23:16 and 15:8 of an address in it.</summary>
    private const byte SelectPageCommand = 0xFF;

    /// <summary>The chip's command register, and the value that restarts the firmware.</summary>
    private const byte ChipCommandRegister = 0x00;
    private const byte RestartFirmware = 0x69;

    /// <summary>The states the firmware goes through once restarted: any of them says it runs.</summary>
    private const byte FirstResetState = 0xA0;
    private const byte LastResetState = 0xAF;

    /// <summary>A report: six bytes a finger for two fingers, then five more.</summary>
    private const int ReportBytes = 17;
    private const int BytesPerFinger = 6;
    private const int FingerCount = 2;

    /// <summary>A finger's first byte: its number above its state, 1 as it lands and 2 while it stays.</summary>
    private const int FingerIdShift = 3;
    private const byte FingerStateMask = 0x07;
    private const byte FingerLanded = 1;
    private const byte FingerMoving = 2;

    /// <summary>The number that is no finger: the report is a function page.</summary>
    private const int FunctionPageId = 30;

    /// <summary>The function of a page that holds a gesture.</summary>
    private const byte GestureFunction = 1;

    /// <summary>What the first bytes of a report read after the firmware restarted by itself.</summary>
    private const byte RestartedPattern = 0x77;

    /// <summary>The first bytes of the firmware's information: its version, the version's complement, two channel counts, then the two ranges.</summary>
    private const int FirmwareInfoBytes = 8;
    private const int LargestRange = 4095;

    /// <summary>The times the chip needs: after a restart, between two looks at its state, and how many looks.</summary>
    private const uint RestartMicroseconds = 35000;
    private const uint StateStepMicroseconds = 10000;
    private const int StateSteps = 100;
    private const int FirmwareInfoTries = 3;

    private readonly II2cController _bus;
    private readonly IDelay _delay;
    private readonly IDriverLog _log;

    public Nt38350(II2cController bus, IDelay delay, IDriverLog log)
    {
        _bus = bus;
        _delay = delay;
        _log = log;
    }

    /// <summary>The firmware's version, and the largest X and Y it reports, once <see cref="Start"/> passed.</summary>
    public byte FirmwareVersion { get; private set; }

    public int MaxX { get; private set; }

    public int MaxY { get; private set; }

    /// <summary>Whether <see cref="Start"/> had to restart the firmware to get an answer.</summary>
    public bool WasRestarted { get; private set; }

    /// <summary>
    /// Finds the controller and reads what its firmware says of itself. The firmware has been
    /// running since the panel was powered, and it follows the panel's state by itself: it is
    /// asked first, and restarted only when it does not answer.
    /// </summary>
    /// <returns>Null when the controller is ready to report, else what did not answer.</returns>
    public string? Start()
    {
        _log.Stage("touch: asking the version");
        I2cStatus asked = ReadFirmwareInfo(out bool valid, out byte version, out byte complement);
        if (valid)
        {
            return null;
        }

        _log.Stage($"touch: {asked} {version:X2} {complement:X2}, restart");
        Span<byte> restart = stackalloc byte[2];
        restart[0] = ChipCommandRegister;
        restart[1] = RestartFirmware;
        I2cStatus restarted = _bus.Transfer(ChipAddress, restart, Span<byte>.Empty);
        if (restarted != I2cStatus.Done)
        {
            return $"no chip: {restarted} at {ChipAddress:X2}, {asked} at {FirmwareAddress:X2}";
        }

        WasRestarted = true;
        _delay.Wait(RestartMicroseconds);

        byte state = 0;
        I2cStatus looked = I2cStatus.Timeout;
        bool runs = false;
        for (int step = 0; step < StateSteps && !runs; step++)
        {
            _delay.Wait(StateStepMicroseconds);
            looked = ReadEventRegister(ResetStateRegister, out state);
            runs = looked == I2cStatus.Done && state >= FirstResetState && state <= LastResetState;
        }

        if (!runs)
        {
            return $"firmware did not come back (state {state:X2}, {looked})";
        }

        for (int attempt = 0; attempt < FirmwareInfoTries; attempt++)
        {
            asked = ReadFirmwareInfo(out valid, out version, out complement);
            if (valid)
            {
                return null;
            }
        }

        return $"no version after a restart ({asked} {version:X2} {complement:X2})";
    }

    /// <summary>Reads what the controller sees on the panel now.</summary>
    /// <param name="report">What it sees, when the result is <see cref="I2cStatus.Done"/>.</param>
    public I2cStatus ReadReport(out TouchReport report)
    {
        report = default;

        Span<byte> register = stackalloc byte[1];
        register[0] = ReportRegister;
        Span<byte> bytes = stackalloc byte[ReportBytes];
        I2cStatus status = _bus.Transfer(FirmwareAddress, register, bytes);
        if (status != I2cStatus.Done)
        {
            return status;
        }

        bool restarted = true;
        for (int i = 0; i < BytesPerFinger; i++)
        {
            restarted &= bytes[i] == RestartedPattern;
        }

        if (restarted)
        {
            report.Kind = TouchReportKind.FirmwareRestarted;
            return I2cStatus.Done;
        }

        int first = bytes[0] >> FingerIdShift;
        if (first == FunctionPageId)
        {
            report.Kind = TouchReportKind.Function;
            report.Function = bytes[1];
            report.Code = bytes[2];
            return I2cStatus.Done;
        }

        if (first > FingerCount)
        {
            // A firmware that watches for gestures, as it does while the panel sleeps, names
            // the gesture where a finger's number goes.
            report.Kind = TouchReportKind.Function;
            report.Function = GestureFunction;
            report.Code = (byte)first;
            return I2cStatus.Done;
        }

        report.Kind = TouchReportKind.Fingers;
        for (int finger = 0; finger < FingerCount; finger++)
        {
            int at = finger * BytesPerFinger;
            int id = bytes[at] >> FingerIdShift;
            int state = bytes[at] & FingerStateMask;
            if (id == 0 || id > FingerCount || (state != FingerLanded && state != FingerMoving))
            {
                continue;
            }

            // Twelve bits each way: the high eight in a byte of their own, the low four sharing one.
            int x = (bytes[at + 1] << 4) | (bytes[at + 3] >> 4);
            int y = (bytes[at + 2] << 4) | (bytes[at + 3] & 0x0F);
            if (x > MaxX || y > MaxY)
            {
                continue;
            }

            if (report.Fingers == 0)
            {
                report.X = x;
                report.Y = y;
            }

            report.Fingers++;
        }

        return I2cStatus.Done;
    }

    /// <summary>Reads the start of the firmware's information and keeps it when it holds together.</summary>
    /// <param name="valid">Whether the version and the ranges are kept.</param>
    /// <param name="version">The two bytes that should add up to 0xFF, for a log.</param>
    private I2cStatus ReadFirmwareInfo(out bool valid, out byte version, out byte complement)
    {
        valid = false;
        version = 0;
        complement = 0;

        I2cStatus status = SelectEventPage();
        if (status != I2cStatus.Done)
        {
            return status;
        }

        Span<byte> register = stackalloc byte[1];
        register[0] = FirmwareInfoRegister;
        Span<byte> info = stackalloc byte[FirmwareInfoBytes];
        status = _bus.Transfer(FirmwareAddress, register, info);
        if (status != I2cStatus.Done)
        {
            return status;
        }

        version = info[0];
        complement = info[1];
        int maxX = (info[4] << 8) | info[5];
        int maxY = (info[6] << 8) | info[7];
        if (version + complement != 0xFF || maxX == 0 || maxX > LargestRange || maxY == 0 || maxY > LargestRange)
        {
            return status;
        }

        FirmwareVersion = version;
        MaxX = maxX;
        MaxY = maxY;
        valid = true;
        return status;
    }

    /// <summary>Reads one register of the page the firmware reports in.</summary>
    private I2cStatus ReadEventRegister(byte register, out byte value)
    {
        value = 0;
        I2cStatus status = SelectEventPage();
        if (status != I2cStatus.Done)
        {
            return status;
        }

        Span<byte> written = stackalloc byte[1];
        written[0] = register;
        Span<byte> read = stackalloc byte[1];
        status = _bus.Transfer(FirmwareAddress, written, read);
        value = read[0];
        return status;
    }

    private I2cStatus SelectEventPage()
    {
        Span<byte> select = stackalloc byte[3];
        select[0] = SelectPageCommand;
        select[1] = (byte)((EventPage >> 16) & 0xFF);
        select[2] = (byte)((EventPage >> 8) & 0xFF);
        return _bus.Transfer(FirmwareAddress, select, Span<byte>.Empty);
    }
}
