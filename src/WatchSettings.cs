using System.Drawing;
using Cosmos.Kernel.System.Diagnostics;
using GlieseOS.Ui;

namespace GlieseOS;

/// <summary>
/// The watch's settings, where PegasiOS has the phone's (src/PegasiOS/Settings/): they stand
/// in for the system an app's code asks. They are kept in memory, so they last until the
/// watch restarts, whatever app is opened or left meanwhile.
/// <para>
/// The accent is the one setting that changes the watch itself: the skin's pictures are
/// painted in it, and the shapes the watch draws take it. The others are kept, and shown
/// again by the app that sets them.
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

    /// <summary>The phone's tiles in the accent, and its picture on Start: the watch has neither, and keeps what is set.</summary>
    public static bool AccentTiles { get; set; } = true;

    public static bool Wallpaper { get; set; }

    /// <summary>The time zone, as its difference with UTC in minutes.</summary>
    public static int TimeOffset { get; set; }

    public static bool Clock24 { get; set; } = true;

    /// <summary>Whether a server gives the network address.</summary>
    public static bool AutomaticAddress { get; set; } = true;

    /// <summary>The address, the subnet mask, the gateway and the DNS server.</summary>
    public static string[] Addresses { get; } = ["192.168.1.42", "255.255.255.0", "192.168.1.1", "192.168.1.1"];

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

    private static Color ToColor(int rgb)
    {
        return Color.FromArgb(0xFF, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);
    }
}
