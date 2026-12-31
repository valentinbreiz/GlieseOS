namespace GlieseOS.Drivers.Haptics;

/// <summary>
/// The vibrator as the kernel uses it: which vibration is felt when several are asked for, when
/// the chip may sleep, and how a chip that does not answer is left alone. The times are on a clock
/// that only goes forward, in milliseconds. Its chip is on a bus of its own, and the kernel's loop
/// is the only one to call it.
/// </summary>
internal sealed class VibratorMotor
{
    /// <summary>The time between two light vibrations: closer, they are felt as one that lasts.</summary>
    private const long LightGapMilliseconds = 40;

    /// <summary>How long after the last vibration the chip may sleep. Waking it takes a few milliseconds.</summary>
    private const long AwakeMilliseconds = 5000;

    /// <summary>How many times in a row it may fail before it is left alone, and for how long: a bus that is stuck holds the loop.</summary>
    private const int FailuresBeforeQuiet = 3;
    private const long QuietMilliseconds = 10000;

    private readonly Cs40l26 _chip;

    private long _started = long.MinValue / 2;
    private long _over;
    private long _quietUntil;
    private int _failuresInARow;

    public VibratorMotor(Cs40l26 chip)
    {
        _chip = chip;
    }

    /// <summary>The vibrator the kernel runs with, null on a machine without one.</summary>
    public static VibratorMotor? Current { get; private set; }

    public Cs40l26 Chip => _chip;

    /// <summary>The vibrations since the start, the light ones that were left out, and those that failed.</summary>
    public int Vibrations { get; private set; }

    public int LeftOut { get; private set; }

    public int Failures { get; private set; }

    /// <summary>Makes a vibrator the kernel's, or takes it away with null.</summary>
    public static void Use(VibratorMotor? motor)
    {
        Current = motor;
    }

    /// <summary>Vibrates, whatever vibrates already.</summary>
    public void Play(Vibration vibration, long now)
    {
        if (now < _quietUntil)
        {
            return;
        }

        if (!_chip.Vibrate(vibration))
        {
            Failures++;
            if (++_failuresInARow >= FailuresBeforeQuiet)
            {
                _failuresInARow = 0;
                _quietUntil = now + QuietMilliseconds;
            }

            return;
        }

        _failuresInARow = 0;
        _started = now;
        _over = now + vibration.Milliseconds;
        Vibrations++;
    }

    /// <summary>Vibrates lightly, unless something vibrates or did a moment ago.</summary>
    public void PlayLight(Vibration vibration, long now)
    {
        if (now < _over || now - _started < LightGapMilliseconds)
        {
            LeftOut++;
            return;
        }

        Play(vibration, now);
    }

    /// <summary>Ends what vibrates.</summary>
    public void Stop(long now)
    {
        if (now < _over)
        {
            _over = now;
            Failures += _chip.Stop() ? 0 : 1;
        }
    }

    /// <summary>Lets the chip sleep once nothing vibrated for a while. The kernel's loop calls it at each pass.</summary>
    public void Step(long now)
    {
        if (_chip.IsAwake && now - _over >= AwakeMilliseconds)
        {
            _chip.Rest();
        }
    }
}
