using System.Drawing;
using Cosmos.Kernel.System.Diagnostics;
using GlieseOS.Ui;

namespace GlieseOS;

/// <summary>
/// The watch's settings, where PegasiOS has the phone's (src/PegasiOS/Settings/): they stand
/// in for the system an app's code asks. They are kept in memory, so they last until the
/// watch restarts, whatever app is opened or left meanwhile.
/// <para>
/// Each changes the watch itself. The accent: the skin's pictures are painted in it, and the
/// shapes the watch draws take it. The colors of the apps in their list, and the wallpaper of
/// the face, which are the phone's tiles and its picture on Start. The time zone and the way the
/// hours are counted, on every clock of the watch (<see cref="WatchClock"/>). The network
/// address: the watch takes it on its network (<see cref="WatchNetwork"/>).
/// </para>
/// </summary>
internal static class WatchSettings
{
    // PegasiOS's accents (src/PegasiOS/Settings/Accent.cs), in its order: the name of each, its
    // color and the color it lights up to under the finger, as 0xRRGGBB. The skin is drawn in
    // the first.
    private static readonly string[] s_accentNames = ["Blue", "Teal", "Green", "Lime", "Amber", "Orange", "Red", "Pink", "Purple", "Slate"];

    private static readonly int[] s_accentColors = [0x2F8FE8, 0x1E9FA8, 0x2EA87E, 0x6FA83A, 0xD9A21B, 0xD97A2B, 0xD25252, 0xD6559A, 0x8A5CD6, 0x5B6B8A];

    private static readonly int[] s_accentPressedColors = [0x7CC4FF, 0x78C5CB, 0x82CBB2, 0xA9CB89, 0xE8C776, 0xE8AF80, 0xE49797, 0xE699C2, 0xB99DE6, 0x9DA6B9];

    /// <summary>How many accents the watch can take.</summary>
    public static int AccentCount => s_accentNames.Length;

    /// <summary>The watch's accent, as its place among the accents.</summary>
    public static int Accent { get; private set; }

    /// <summary>Whether every app of the list is in the accent. They take three colors in turn otherwise.</summary>
    public static bool AccentTiles { get; set; } = true;

    /// <summary>What the face shows behind the time, once it comes back.</summary>
    public static FaceWallpaper Wallpaper { get; private set; }

    /// <summary>The time zone, as its difference with UTC in minutes.</summary>
    public static int TimeOffset { get; private set; }

    /// <summary>Whether the clock counts 24 hours. It counts 12, with AM and PM, otherwise.</summary>
    public static bool Clock24 { get; private set; } = true;

    /// <summary>How the watch takes its network address. What it has is <see cref="WatchNetwork.Status"/>'s to say.</summary>
    public static AddressSettings Address { get; private set; } = AddressSettings.Default;

    /// <summary>The name of an accent, empty when the watch has none at that place.</summary>
    public static string AccentName(int index)
    {
        return index >= 0 && index < s_accentNames.Length ? s_accentNames[index] : string.Empty;
    }

    /// <summary>The color of an accent, as 0xRRGGBB.</summary>
    public static int AccentColor(int index)
    {
        return s_accentColors[index];
    }

    /// <summary>
    /// Gives the watch another accent: the skin is painted in it, and what is drawn from now
    /// on has it. The watch keeps the accent it had when the skin could not be painted.
    /// </summary>
    public static void SetAccent(int index)
    {
        if (index < 0 || index >= s_accentNames.Length || index == Accent)
        {
            return;
        }

        int rgb = s_accentColors[index];
        int pressedRgb = s_accentPressedColors[index];
        if (!WatchSkin.UseAccent(rgb, pressedRgb))
        {
            return;
        }

        Accent = index;
        WatchColors.Accent = ToColor(rgb);
        WatchColors.AccentLight = ToColor(pressedRgb);

        Log.WriteString("[GlieseOS] accent ");
        Log.WriteString(s_accentNames[index]);
        Log.WriteString("\n");
    }

    /// <summary>Gives the face another wallpaper.</summary>
    public static void SetWallpaper(FaceWallpaper wallpaper)
    {
        Wallpaper = wallpaper;
        Log.WriteString($"[GlieseOS] wallpaper {wallpaper}\n");
    }

    /// <summary>Has every clock of the watch show the time of another time zone.</summary>
    public static void SetTimeOffset(int minutes)
    {
        TimeOffset = minutes;
        WatchClock.WriteToLog();
    }

    /// <summary>Has every clock of the watch count 24 hours, or 12.</summary>
    public static void SetClock24(bool clock24)
    {
        Clock24 = clock24;
        WatchClock.WriteToLog();
    }

    /// <summary>Has a DHCP server give the watch its address. The one set by hand is kept for the next time.</summary>
    public static void SetAutomaticAddress()
    {
        if (!Address.Automatic)
        {
            UseAddress(new AddressSettings(true, Address.Address, Address.SubnetMask, Address.Gateway, Address.DnsServer));
        }
    }

    /// <summary>Gives the watch an address by hand.</summary>
    /// <returns>False when the four are no address the watch can take: nothing changed.</returns>
    public static bool SetManualAddress(string address, string subnetMask, string gateway, string dnsServer)
    {
        if (!AddressSettings.IsValidManual(address, subnetMask, gateway, dnsServer))
        {
            return false;
        }

        UseAddress(new AddressSettings(false, address, subnetMask, gateway, dnsServer));
        return true;
    }

    private static void UseAddress(AddressSettings address)
    {
        Address = address;
        WatchNetwork.Use(address);
    }

    private static Color ToColor(int rgb)
    {
        return Color.FromArgb(0xFF, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);
    }
}
