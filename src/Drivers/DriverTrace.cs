using System.Collections.Generic;

namespace GlieseOS.Drivers;

/// <summary>
/// The stages the watch's drivers named while they started, kept in memory: Cosmos clears the
/// panel once the drivers have started, so what they read on the way (clocks, pins, what a
/// controller says it is) would be gone by the time anyone looks. A build made to try the
/// drivers says them on the network, by what they are about. Written from the thread that
/// starts the drivers, read once they have started.
/// </summary>
internal static class DriverTrace
{
    /// <summary>What the stages are about: the touchscreen's drivers, the crown's, the vibrator's, the voltages turned on, the WiFi chip's, the Bluetooth chip's, the battery's, and the reading of the interrupt controller.</summary>
    public const string Touch = "touch";
    public const string Crown = "crown";
    public const string Vibrator = "vibrator";
    public const string Supplies = "supplies";
    public const string Wifi = "wifi";
    public const string Bluetooth = "bluetooth";
    public const string Battery = "battery";
    public const string Interrupts = "interrupts";

    /// <summary>No start names more stages than this about one thing; past it that trace stops growing.</summary>
    private const int Capacity = 192;

    private static readonly List<string> s_touch = [];
    private static readonly List<string> s_crown = [];
    private static readonly List<string> s_vibrator = [];
    private static readonly List<string> s_supplies = [];
    private static readonly List<string> s_wifi = [];
    private static readonly List<string> s_bluetooth = [];
    private static readonly List<string> s_battery = [];
    private static readonly List<string> s_interrupts = [];

    /// <summary>The stages named so far about <paramref name="topic"/>, the oldest first.</summary>
    public static IReadOnlyList<string> Of(string topic)
    {
        return ListOf(topic);
    }

    public static void Add(string topic, string text)
    {
        List<string> lines = ListOf(topic);
        if (lines.Count < Capacity)
        {
            lines.Add(text);
        }
    }

    private static List<string> ListOf(string topic)
    {
        return topic switch
        {
            Crown => s_crown,
            Vibrator => s_vibrator,
            Supplies => s_supplies,
            Wifi => s_wifi,
            Bluetooth => s_bluetooth,
            Battery => s_battery,
            Interrupts => s_interrupts,
            _ => s_touch,
        };
    }
}
