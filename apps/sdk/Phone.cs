// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

namespace GlieseOS.Sdk;

/// <summary>
/// The phone as a whole, its clock and the date and time, what the system found of the machine
/// when it started and how its network is set: the "system" interface. An app has it when its
/// package.xml asks, with &lt;Uses interface="system" /&gt;; without it, the app is not loaded.
/// </summary>
public static class Phone
{
    /// <summary>Milliseconds since the phone started.</summary>
    public static uint Uptime => SystemImports.Uptime();

    /// <summary>
    /// The date and the time it is, in the phone's time zone, which <see cref="Settings" />
    /// sets. An app reads it here: .NET's DateTime.Now has no clock on the phone and throws.
    /// </summary>
    public static LocalTime Time => SystemImports.Time();

    /// <summary>The time zone, as its difference with UTC in minutes: 60 for UTC+01:00.</summary>
    public static int TimeOffset => SystemImports.TimeOffset();

    /// <summary>Whether the clock counts 24 hours. It counts 12, with AM and PM, otherwise.</summary>
    public static bool Clock24 => SystemImports.Clock24();

    /// <summary>
    /// The panel the phone draws on: its size in pixels, and the display that drives it, with
    /// an empty name when the system found none.
    /// </summary>
    public static PanelInfo Panel => SystemImports.Panel();

    /// <summary>How many cores of the processor are online.</summary>
    public static int Cores => (int)SystemImports.Cores();

    /// <summary>The machine's memory, in megabytes.</summary>
    public static int Ram => (int)SystemImports.Ram();

    /// <summary>
    /// The phone's storage: the first disk the system found and its size in megabytes, with
    /// an empty name when it found none.
    /// </summary>
    public static DiskInfo Disk => SystemImports.Disk();

    /// <summary>What stands for the finger, as its driver names it. Empty when the system found none.</summary>
    public static string Pointer => SystemImports.Pointer();

    /// <summary>The kernel the phone runs on, with its version.</summary>
    public static string Kernel => SystemImports.Kernel();

    /// <summary>
    /// How the phone's network is set now: its device, its hardware address, and the address,
    /// the subnet mask, the gateway and the DNS server it has, each a text that is empty for
    /// what the device does not have. It asks for its address by itself, and a read waits for
    /// nothing.
    /// </summary>
    public static NetworkInfo Network => SystemImports.Network();

    /// <summary>Whether the system runs on a watch or on a phone.</summary>
    public static DeviceForm Form => SystemImports.Form();

    /// <summary>The battery as it is now. Its Present is false when the system knows of none.</summary>
    public static BatteryInfo Battery => SystemImports.Battery();

    /// <summary>How far the device is on its network, and which one. It changes while an app runs.</summary>
    public static LinkInfo Link => SystemImports.Link();
}
