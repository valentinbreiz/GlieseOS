using GlieseOS.Drivers.Haptics;
using GlieseOS.Timekeeping;

namespace GlieseOS.Hardware;

/// <summary>
/// What the device says to the skin: its four vibrations, by what they are for. The kernel's loop
/// calls it, and nothing else does. On a device whose vibrator has no driver nothing happens.
/// </summary>
internal static class Vibrator
{
    // Set by feel on a watch: twice these strengths was too much. The first two are stronger than
    // the ring, and too short for the vibrator to get there.
    private static readonly Vibration s_tick = new(Level: 0x28, Milliseconds: 12);
    private static readonly Vibration s_knock = new(Level: 0x50, Milliseconds: 28);
    private static readonly Vibration s_ring = new(Level: 0x20, Milliseconds: 400);
    private static readonly Vibration s_notice = new(Level: 0x20, Milliseconds: 200);

    /// <summary>A step of something that scrolls, or of a number that is picked: barely felt.</summary>
    public static void Tick()
    {
        VibratorMotor.Current?.PlayLight(s_tick, Timekeeper.Milliseconds);
    }

    /// <summary>What was waited for is there: the menu of a button that is held, or the device itself once it has started.</summary>
    public static void Knock()
    {
        VibratorMotor.Current?.Play(s_knock, Timekeeper.Milliseconds);
    }

    /// <summary>One beat of what rings.</summary>
    public static void Ring()
    {
        VibratorMotor.Current?.Play(s_ring, Timekeeper.Milliseconds);
    }

    /// <summary>The phone has a notification: half a beat of what rings, once.</summary>
    public static void Notice()
    {
        VibratorMotor.Current?.Play(s_notice, Timekeeper.Milliseconds);
    }

    /// <summary>Ends what vibrates.</summary>
    public static void Stop()
    {
        VibratorMotor.Current?.Stop(Timekeeper.Milliseconds);
    }

    /// <summary>Lets the vibrator's chip sleep once it is not used. The kernel's loop calls it at each pass.</summary>
    public static void Step()
    {
        VibratorMotor.Current?.Step(Timekeeper.Milliseconds);
    }
}
