using System;
using System.Buffers.Binary;
using GlieseOS.Drivers.I2c;
using GlieseOS.Drivers.Power;

namespace GlieseOS.Drivers.Haptics;

/// <summary>
/// The Cirrus Logic CS40L26, the chip that drives the vibrator of the Pixel Watch 3, over its I2C
/// bus. It has a processor of its own, whose program in read-only memory is enough to vibrate at a
/// strength, for a time: no firmware is loaded into it. A command is a word in its mailbox, which
/// reads 0 once the processor took it. Registers are 32 bits wide, at addresses of 32 bits, both
/// with their first byte highest.
/// <para>
/// The chip makes the vibrator's voltage from the battery's, and as it starts it would draw up to
/// 4.5 A for it. The watch's own system holds it to 1.35 A and 10 V: so does this, and nothing
/// vibrates until these limits were read back. The chip forgets them when it sleeps, and they are
/// written again each time it is woken.
/// </para>
/// </summary>
internal sealed class Cs40l26
{
    /// <summary>The chip's address on its bus.</summary>
    public const byte Address = 0x43;

    /// <summary>The longest a vibration may be stronger than <see cref="MostLevelHeld"/>: a knock, not a buzz.</summary>
    public const int LongestKnockMilliseconds = 40;

    /// <summary>The most a vibration that lasts is given: the strength the chip has set as it starts.</summary>
    public const byte MostLevelHeld = 0x40;

    // What the chip is.
    private const uint Device = 0x0000;
    private const uint DeviceMask = 0xFFFFFF;
    private const uint RevisionMask = 0xFF;

    // Its settings.
    private const uint Blocks = 0x201C;
    private const uint ClockInput = 0x2C04;
    private const uint ClockDetection = 0x2C28;
    private const uint BoostVoltage = 0x3800;
    private const uint BatteryGuard = 0x6404;
    private const uint Events = 0x10010;

    /// <summary>The processor's mailbox, and its commands.</summary>
    private const uint Mailbox = 0x13020;
    private const uint StayAwake = 0x02000003;
    private const uint MaySleep = 0x02000004;
    private const uint StopVibrating = 0x05000000;
    private const uint Buzz = 0x01800080;

    // The memory of the processor's program, of the revisions named below.
    private const uint ProgramState = 0x02800FA8;
    private const uint ProgramRuns = 2;
    private const uint PinEffects = 0x02806FC4;
    private const uint NoEffect = 0x1FF;
    private const uint BuzzSettings = 0x02807008;

    /// <summary>The clock kept from following an outside one: the processor may lock up if it vibrates meanwhile.</summary>
    private const uint OwnClock = 1u << 11;

    /// <summary>The limits: 10 V, in steps of 50 mV from 2.5 V, held as a limit, and 1.35 A, in steps of 50 mA from 0.8 A.</summary>
    private const uint TenVolts = 150;
    private const uint IsLimit = 1u << 2;
    private const uint PeakCurrent = 11;

    /// <summary>What weakens a vibration while the battery's voltage is under 3 V, in steps of 47 mV: the watch would go off.</summary>
    private const uint GuardOn = 1u << 12;
    private const uint GuardMask = 0x1F;
    private const uint ThreeVolts = 12;

    /// <summary>The events that say the chip stopped by itself: too much voltage, too little, a short of its supply, heat, a short of the vibrator.</summary>
    private const uint Faults = (1u << 20) | (1u << 21) | (1u << 22) | (1u << 26) | (1u << 27);

    /// <summary>The frequency the watch's vibrator is made for, and the chip's unit of time.</summary>
    private const uint Hertz = 150;
    private const int UnitMilliseconds = 4;

    private const uint ResetMicroseconds = 2000;
    private const uint StartMicroseconds = 7000;
    private const uint RetryMicroseconds = 1000;
    private const int StartTries = 10;

    /// <summary>A chip that sleeps does not answer the first call, which wakes it.</summary>
    private const int WakeTries = 5;
    private const uint LookMicroseconds = 250;
    private const int MailboxLooks = 20;

    /// <summary>How many times a chip that stopped by itself is started again.</summary>
    private const int MostRestarts = 3;

    private const int WordBytes = 4;

    private readonly II2cController _bus;
    private readonly Pm5100Pin? _reset;
    private readonly IDelay _delay;
    private readonly IDriverLog _log;

    /// <summary>The settings that are changed by a few bits, as the chip starts with them and those bits changed.</summary>
    private uint _blocks;
    private uint _clockInput;
    private uint _boostControl;
    private uint _guard;

    /// <summary>The vibration the chip is set to, none once it slept.</summary>
    private uint _levelSet;
    private uint _unitsSet;
    private bool _stopped;

    /// <param name="reset">The pin that lets the chip run, null when there is none to use.</param>
    public Cs40l26(II2cController bus, Pm5100Pin? reset, IDelay delay, IDriverLog log)
    {
        _bus = bus;
        _reset = reset;
        _delay = delay;
        _log = log;
    }

    /// <summary>What the chip says it is.</summary>
    public uint Kind { get; private set; }
    public uint Revision { get; private set; }

    /// <summary>Whether the chip is kept from sleeping. It is ready at once then.</summary>
    public bool IsAwake { get; private set; }

    /// <summary>The faults the chip said since the start, and how many times it was started again for them.</summary>
    public uint FaultsSeen { get; private set; }
    public int Restarts { get; private set; }

    /// <summary>What did not go well last, empty for nothing.</summary>
    public string Problem { get; private set; } = string.Empty;

    /// <summary>Restarts the chip, checks what it is, and sets its limits.</summary>
    /// <returns>Null when it can vibrate, else what did not go well.</returns>
    public string? Start()
    {
        IsAwake = false;
        Restart();
        _log.Stage("vibrator: asking the chip what it is");
        Span<uint> identity = stackalloc uint[2];
        I2cStatus status = I2cStatus.NoAcknowledge;
        for (int attempt = 0; attempt < StartTries && status != I2cStatus.Done; attempt++)
        {
            status = Read(Device, identity);
            if (status != I2cStatus.Done)
            {
                _delay.Wait(RetryMicroseconds);
            }
        }

        if (status != I2cStatus.Done)
        {
            return $"no chip: {status} at {Address:X2}";
        }

        Kind = identity[0] & DeviceMask;
        Revision = identity[1] & RevisionMask;
        _log.Stage($"vibrator: chip {Kind:X}, revision {Revision:X}");

        // The addresses in its program's memory are those of these revisions.
        if (Kind is not (0x40A260 or 0x40A270) || Revision is not (0xA1 or 0xB0 or 0xB1))
        {
            return $"not a chip known ({Kind:X} {Revision:X})";
        }

        return WaitForProgram() ?? WakeUp() ?? ReadSettings() ?? SetLimits() ?? Quieten();
    }

    /// <summary>
    /// Vibrates, in the place of what still vibrates. It returns once the chip was told, not once it
    /// is over. Thread context, one caller at a time.
    /// </summary>
    /// <returns>Whether the chip was told. <see cref="Problem"/> says what did not go well.</returns>
    public bool Vibrate(Vibration vibration)
    {
        if (!IsAwake)
        {
            string? failure = _stopped ? StartAgain() : WakeUp() ?? SetLimits();
            if (failure is not null)
            {
                return Fail(failure);
            }
        }

        uint units = (uint)Math.Max(1, vibration.Milliseconds / UnitMilliseconds);
        uint level = vibration.Milliseconds > LongestKnockMilliseconds ? Math.Min(vibration.Level, MostLevelHeld) : vibration.Level;
        if (!IsTaken())
        {
            return Fail("the last command was not taken");
        }

        if (level != _levelSet || units != _unitsSet)
        {
            I2cStatus set = Write(BuzzSettings, [Hertz, level, units]);
            if (set != I2cStatus.Done)
            {
                return Fail($"strength not set ({set})");
            }

            _levelSet = level;
            _unitsSet = units;
        }

        I2cStatus status = Write(Mailbox, [Buzz]);
        return status == I2cStatus.Done || Fail($"not told to vibrate ({status})");
    }

    /// <summary>Ends what vibrates.</summary>
    public bool Stop()
    {
        if (!IsAwake)
        {
            return true;
        }

        I2cStatus status = IsTaken() ? Write(Mailbox, [StopVibrating]) : I2cStatus.Timeout;
        return status == I2cStatus.Done || Fail($"not told to stop ({status})");
    }

    /// <summary>
    /// Lets the chip sleep, which it does by itself soon after. What stopped it meanwhile, if
    /// something did, is looked at first: it is then started again before it next vibrates.
    /// </summary>
    public void Rest()
    {
        if (!IsAwake)
        {
            return;
        }

        IsAwake = false;
        bool isTaken = IsTaken();
        Span<uint> events = stackalloc uint[1];
        if (Read(Events, events) == I2cStatus.Done && (events[0] & Faults) != 0)
        {
            FaultsSeen |= events[0] & Faults;
            _stopped = true;
            Fail($"it stopped by itself ({events[0] & Faults:X})");
        }

        // A chip that takes no command is started again as well: it would be told over the last one.
        if (isTaken)
        {
            Write(Mailbox, [MaySleep]);
        }
        else
        {
            _stopped = true;
            Fail("the last command was not taken");
        }
    }

    /// <summary>Stops the chip and lets it go with the pin it has for that. Without one it goes on as it is.</summary>
    private void Restart()
    {
        if (_reset is null)
        {
            _log.Stage("vibrator: no pin to restart the chip with");
            return;
        }

        _log.Stage("vibrator: restarting the chip");
        string? failure = _reset.Set(high: false, out string before);
        _log.Stage($"vibrator: pin {before}");
        if (failure is null)
        {
            _delay.Wait(ResetMicroseconds);
            failure = _reset.Set(high: true, out before);
            _delay.Wait(StartMicroseconds);
        }

        _log.Stage($"vibrator: {failure ?? $"let go, pin {before}"}");
    }

    private string? StartAgain()
    {
        if (Restarts >= MostRestarts)
        {
            return "given up on";
        }

        Restarts++;
        string? failure = Start();
        _stopped = failure is not null;
        return failure;
    }

    private string? WaitForProgram()
    {
        Span<uint> state = stackalloc uint[1];
        I2cStatus status = I2cStatus.Done;
        for (int attempt = 0; attempt < StartTries; attempt++)
        {
            status = Read(ProgramState, state);
            if (status == I2cStatus.Done && state[0] == ProgramRuns)
            {
                return null;
            }

            _delay.Wait(RetryMicroseconds);
        }

        return $"its program does not run ({status}, {state[0]:X})";
    }

    /// <summary>Wakes the chip, and keeps it awake.</summary>
    private string? WakeUp()
    {
        I2cStatus status = I2cStatus.NoAcknowledge;
        for (int attempt = 0; attempt < WakeTries && status != I2cStatus.Done; attempt++)
        {
            status = Write(Mailbox, [StayAwake]);
            if (status != I2cStatus.Done)
            {
                _delay.Wait(RetryMicroseconds);
            }
        }

        if (status != I2cStatus.Done)
        {
            return $"does not wake ({status})";
        }

        _levelSet = 0;
        _unitsSet = 0;
        return IsTaken() ? null : "woken, and takes no command";
    }

    /// <summary>Reads the settings of which a few bits are changed, as they are after a restart.</summary>
    private string? ReadSettings()
    {
        Span<uint> boost = stackalloc uint[3];
        Span<uint> word = stackalloc uint[1];
        I2cStatus status = Read(BoostVoltage, boost);
        _boostControl = boost[1] | IsLimit;
        if (status == I2cStatus.Done)
        {
            status = Read(Blocks, word);
            _blocks = word[0] | GuardOn;
        }

        if (status == I2cStatus.Done)
        {
            status = Read(ClockInput, word);
            _clockInput = word[0] | OwnClock;
        }

        if (status == I2cStatus.Done)
        {
            status = Read(BatteryGuard, word);
            _guard = (word[0] & ~GuardMask) | ThreeVolts;
        }

        _log.Stage($"vibrator: was at {boost[0]:X} {boost[1]:X} {boost[2]:X}, {_blocks & ~GuardOn:X}");
        return status == I2cStatus.Done ? null : $"settings not read ({status})";
    }

    /// <summary>Writes the settings the chip forgets when it sleeps, and reads its limits back.</summary>
    /// <returns>Null once the limits hold, and the chip may then be told to vibrate.</returns>
    private string? SetLimits()
    {
        I2cStatus status = Write(ClockDetection, [0]);
        status = status == I2cStatus.Done ? Write(ClockInput, [_clockInput]) : status;
        status = status == I2cStatus.Done ? Write(BoostVoltage, [TenVolts, _boostControl, PeakCurrent]) : status;
        status = status == I2cStatus.Done ? Write(BatteryGuard, [_guard]) : status;
        status = status == I2cStatus.Done ? Write(Blocks, [_blocks]) : status;
        Span<uint> boost = stackalloc uint[3];
        status = status == I2cStatus.Done ? Read(BoostVoltage, boost) : status;
        if (status != I2cStatus.Done)
        {
            return $"limits not set ({status})";
        }

        if (boost[0] != TenVolts || boost[1] != _boostControl || boost[2] != PeakCurrent)
        {
            return $"limits not kept ({boost[0]:X} {boost[1]:X} {boost[2]:X})";
        }

        IsAwake = true;
        return null;
    }

    /// <summary>Has nothing vibrate for the chip's own pins, which the watch leaves loose, and forgets the events of its start.</summary>
    private string? Quieten()
    {
        I2cStatus status = Write(PinEffects, [NoEffect, NoEffect]);
        status = status == I2cStatus.Done ? Write(Events, [uint.MaxValue]) : status;
        if (status != I2cStatus.Done)
        {
            IsAwake = false;
            return $"not made quiet ({status})";
        }

        _log.Stage("vibrator: held to 1.35 A and 10 V, ready");
        return null;
    }

    /// <summary>Waits a moment for the processor to have taken the last command.</summary>
    private bool IsTaken()
    {
        Span<uint> mailbox = stackalloc uint[1];
        for (int look = 0; look < MailboxLooks; look++)
        {
            if (Read(Mailbox, mailbox) == I2cStatus.Done && mailbox[0] == 0)
            {
                return true;
            }

            _delay.Wait(LookMicroseconds);
        }

        return false;
    }

    /// <summary>Keeps what did not go well, and takes the chip for asleep: the next vibration starts by waking it.</summary>
    private bool Fail(string problem)
    {
        Problem = problem;
        IsAwake = false;
        return false;
    }

    /// <summary>Writes registers that follow each other.</summary>
    private I2cStatus Write(uint register, ReadOnlySpan<uint> values)
    {
        Span<byte> written = stackalloc byte[WordBytes * (1 + values.Length)];
        BinaryPrimitives.WriteUInt32BigEndian(written, register);
        for (int i = 0; i < values.Length; i++)
        {
            BinaryPrimitives.WriteUInt32BigEndian(written[(WordBytes * (1 + i))..], values[i]);
        }

        return _bus.Transfer(Address, written, Span<byte>.Empty);
    }

    /// <summary>Reads registers that follow each other.</summary>
    private I2cStatus Read(uint register, Span<uint> values)
    {
        Span<byte> written = stackalloc byte[WordBytes];
        BinaryPrimitives.WriteUInt32BigEndian(written, register);
        Span<byte> read = stackalloc byte[WordBytes * values.Length];
        read.Clear();
        I2cStatus status = _bus.Transfer(Address, written, read);
        for (int i = 0; i < values.Length; i++)
        {
            values[i] = BinaryPrimitives.ReadUInt32BigEndian(read[(WordBytes * i)..]);
        }

        return status;
    }
}
