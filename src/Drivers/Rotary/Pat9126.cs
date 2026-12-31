using System;
using GlieseOS.Drivers.I2c;

namespace GlieseOS.Drivers.Rotary;

/// <summary>
/// The PixArt PAT9126, the sensor that watches the crown of the Pixel Watch 3 turn, over its
/// I2C bus. It lights the crown's shaft with a laser and counts how far what it sees moved. A
/// register is one byte, written with its number before it and read after it.
/// </summary>
internal sealed class Pat9126
{
    /// <summary>The sensor's address on its bus.</summary>
    public const byte Address = 0x75;

    // The sensor's registers.
    private const byte Product = 0x00;
    private const byte MotionStatus = 0x02;
    private const byte MotionXLow = 0x03;
    private const byte MotionYLow = 0x04;
    private const byte SleepMode = 0x05;
    private const byte Configuration = 0x06;
    private const byte WriteProtection = 0x09;
    private const byte ResolutionX = 0x0D;
    private const byte ResolutionY = 0x0E;
    private const byte MotionHigh = 0x12;
    private const byte FrameAverage = 0x17;
    private const byte MotionFormat = 0x19;
    private const byte AutoExposure = 0x2B;
    private const byte SmallestExposure = 0x2D;
    private const byte SupplyRange = 0x4B;
    private const byte SensorMode = 0x7C;
    private const byte Bank = 0x7F;

    /// <summary>What the sensor says it is.</summary>
    private const byte ProductNumber = 0x31;

    /// <summary>What restarts it, and what lets its settings be written.</summary>
    private const byte Restart = 0x97;
    private const byte Unprotected = 0x5A;
    private const byte Protected = 0x00;

    /// <summary>The motion on twelve bits, for a supply of 1.8 V, awake for good, its motion line driven.</summary>
    private const byte TwelveBits = 0x04;
    private const byte LowSupply = 0x04;
    private const byte AlwaysAwake = 0xA0;
    private const byte DrivenMotionLine = 0x82;
    private const byte ExposureOn = 0x6D;

    /// <summary>The finest steps along the way the crown turns, and none along its shaft.</summary>
    private const byte FinestSteps = 0xFF;
    private const byte NoSteps = 0x00;

    /// <summary>In the motion's status: something moved since it was read.</summary>
    private const byte Moved = 1 << 7;

    /// <summary>The motion's twelve bits: where the four high ones are, and its sign.</summary>
    private const int HighMask = 0xF0;
    private const int HighShift = 4;
    private const int SignBit = 0x800;
    private const int Range = 0x1000;

    private const uint RestartMicroseconds = 1000;
    private const int RestartTries = 20;
    private const uint RetryMicroseconds = 1000;
    private const int WriteTries = 4;

    private readonly II2cController _bus;
    private readonly IDelay _delay;
    private readonly IDriverLog _log;

    public Pat9126(II2cController bus, IDelay delay, IDriverLog log)
    {
        _bus = bus;
        _delay = delay;
        _log = log;
    }

    /// <summary>Finds the sensor, restarts it and sets it to count.</summary>
    /// <returns>Null when it counts, else what did not answer.</returns>
    public string? Start()
    {
        _log.Stage("crown: asking the sensor what it is");
        I2cStatus status = Read(Product, out byte product);
        if (status != I2cStatus.Done)
        {
            return $"no sensor: {status} at {Address:X2}";
        }

        if (product != ProductNumber)
        {
            return $"not the sensor ({product:X2})";
        }

        // Neither can be read back: one chooses what is read, the other clears itself. Their answer
        // stops nothing, as in the watch's own system: the watch's sensor leaves one of the two
        // without an acknowledgement. The settings that follow are read back.
        I2cStatus bank = Write(Bank, 0);
        I2cStatus restart = Write(Configuration, Restart);
        _log.Stage($"crown: bank {bank}, restart {restart}");
        status = WaitForRestart();
        if (status != I2cStatus.Done)
        {
            return $"gone after its restart ({status})";
        }

        string? failure = Set(WriteProtection, Unprotected)
            ?? Set(ResolutionX, FinestSteps)
            ?? Set(ResolutionY, NoSteps)
            ?? Set(MotionFormat, TwelveBits)
            ?? Set(SupplyRange, LowSupply);
        if (failure is not null)
        {
            return failure;
        }

        // The watch's own system goes on without these.
        Try(SensorMode, DrivenMotionLine);
        Try(AutoExposure, ExposureOn);
        Try(SmallestExposure, 0);
        Try(SleepMode, AlwaysAwake);
        Try(WriteProtection, Protected);

        // What it counted while it was set is not the crown's.
        ReadMotion(out _);
        return null;
    }

    /// <summary>Reads how far the crown turned since the last call.</summary>
    /// <param name="counts">In the sensor's steps, positive when the crown turns towards the end of a list; 0 unless the result is <see cref="I2cStatus.Done"/>.</param>
    public I2cStatus ReadMotion(out int counts)
    {
        counts = 0;
        I2cStatus status = Read(MotionStatus, out byte motion);
        if (status != I2cStatus.Done || (motion & Moved) == 0)
        {
            return status;
        }

        // All three, the shaft's own way included: the sensor counts on from there once they are read.
        status = Read(MotionXLow, out byte low);
        if (status == I2cStatus.Done)
        {
            status = Read(MotionYLow, out _);
        }

        byte high = 0;
        if (status == I2cStatus.Done)
        {
            status = Read(MotionHigh, out high);
        }

        if (status == I2cStatus.Done)
        {
            int value = ((high & HighMask) << HighShift) | low;

            // The way the sensor sits in the watch, it counts down when the crown turns towards the end.
            counts = -((value & SignBit) == 0 ? value : value - Range);
        }

        return status;
    }

    /// <summary>Reads how bright what the sensor sees is, on average: near 0, its laser has no power.</summary>
    public I2cStatus ReadLight(out byte light)
    {
        return Read(FrameAverage, out light);
    }

    /// <summary>Waits until the sensor says what it is again.</summary>
    private I2cStatus WaitForRestart()
    {
        I2cStatus status = I2cStatus.NoAcknowledge;
        for (int attempt = 0; attempt < RestartTries; attempt++)
        {
            _delay.Wait(RestartMicroseconds);
            status = Read(Product, out byte product);
            if (status == I2cStatus.Done && product == ProductNumber)
            {
                return status;
            }
        }

        return status;
    }

    /// <summary>Writes a setting the sensor counts without, and says when it does not read back.</summary>
    private void Try(byte register, byte value)
    {
        if (Set(register, value) is string failure)
        {
            _log.Stage($"crown: {failure}");
        }
    }

    /// <summary>Writes a setting until it reads back.</summary>
    /// <returns>Null once it does, else what it reads.</returns>
    private string? Set(byte register, byte value)
    {
        I2cStatus status = I2cStatus.Done;
        byte read = 0;
        for (int attempt = 0; attempt < WriteTries; attempt++)
        {
            status = Write(register, value);
            if (status == I2cStatus.Done)
            {
                status = Read(register, out read);
            }

            if (status == I2cStatus.Done && read == value)
            {
                return null;
            }

            _delay.Wait(RetryMicroseconds);
        }

        return $"setting {register:X2} reads {read:X2}, not {value:X2} ({status})";
    }

    private I2cStatus Write(byte register, byte value)
    {
        Span<byte> written = stackalloc byte[2];
        written[0] = register;
        written[1] = value;
        return _bus.Transfer(Address, written, Span<byte>.Empty);
    }

    private I2cStatus Read(byte register, out byte value)
    {
        Span<byte> written = stackalloc byte[1];
        written[0] = register;
        Span<byte> read = stackalloc byte[1];
        read[0] = 0;
        I2cStatus status = _bus.Transfer(Address, written, read);
        value = read[0];
        return status;
    }
}
