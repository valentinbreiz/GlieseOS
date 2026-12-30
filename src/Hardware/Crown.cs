using System.Diagnostics;
using Aura.UI.Input;
using GlieseOS.Drivers.Power;
using GlieseOS.Drivers.Rotary;
using GlieseOS.Drivers.Spmi;

namespace GlieseOS.Hardware;

/// <summary>
/// The watch's crown: how far it turned, from its sensor (<see cref="RotarySensor"/>), and
/// whether it is pressed, from the power chip, whose power key it is (<see cref="Pm5100"/>).
/// The kernel's loop reads it, and nothing else does. On a machine without one it never turns.
/// </summary>
internal static class Crown
{
    /// <summary>
    /// The sensor's steps in a turn of the crown. A guess, until one is turned: the watch's own
    /// sources name that number as the sensor's usual count, and do not say of what.
    /// </summary>
    private const int StepsPerTurn = 350;

    /// <summary>The notches a turn is made to count for. One is a number of a picker: a turn is a day's hours.</summary>
    private const int NotchesPerTurn = 24;

    /// <summary>The time between two looks at the key.</summary>
    private const long KeyPeriodMilliseconds = 10;

    private static long s_lastKey;

    /// <summary>What is left of the steps once they are made parts of a notch.</summary>
    private static int s_rest;

    /// <summary>Whether the crown is pressed.</summary>
    public static bool IsPressed { get; private set; }

    /// <summary>The times it was pressed since the start, and the looks at it that failed.</summary>
    public static int Presses { get; private set; }

    public static int Failures { get; private set; }

    /// <summary>Reads the crown. The kernel's loop calls it at each pass.</summary>
    /// <returns>How far it turned since the last call, <see cref="PointerManager.WheelNotch"/> a notch, positive towards the end of a list.</returns>
    public static int Read()
    {
        ReadKey();
        if (RotarySensor.Current is not RotarySensor sensor)
        {
            return 0;
        }

        // A kernel that gets no timer interrupt has no thread to read the sensor from.
        if (sensor.PolledByKernel)
        {
            sensor.PollIfDue();
        }

        s_rest += sensor.Take() * NotchesPerTurn * PointerManager.WheelNotch;
        int turned = s_rest / StepsPerTurn;
        s_rest -= turned * StepsPerTurn;
        return turned;
    }

    private static void ReadKey()
    {
        if (Pm5100.Current is not { HasCrownKey: true } chip)
        {
            return;
        }

        long now = Stopwatch.GetTimestamp() * 1000 / Stopwatch.Frequency;
        if (now - s_lastKey < KeyPeriodMilliseconds)
        {
            return;
        }

        s_lastKey = now;
        if (chip.ReadCrownKey(out bool pressed) != SpmiStatus.Done)
        {
            // A look that failed is not the crown let go.
            Failures++;
            return;
        }

        Presses += pressed && !IsPressed ? 1 : 0;
        IsPressed = pressed;
    }
}
