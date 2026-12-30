using System;
using Aura.UI.Touch;
using Cosmos.Kernel.System.Diagnostics;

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
    /// <summary>The watch's accent, as its place in <see cref="Aura.UI.Touch.Accent.Palette"/>.</summary>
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

    /// <summary>
    /// Gives the watch another accent: the skin is painted in it, and what is drawn from now
    /// on has it. The watch keeps the accent it had when the skin could not be painted.
    /// </summary>
    public static void SetAccent(int index)
    {
        if (index < 0 || index >= Aura.UI.Touch.Accent.Palette.Length || index == Accent)
        {
            return;
        }

        Aura.UI.Touch.Accent accent = Aura.UI.Touch.Accent.Palette[index];
        try
        {
            TouchSkin.UseAccent(accent);
        }
        catch (Exception ex)
        {
            Log.WriteString("[GlieseOS] accent failed: ");
            Log.WriteString(ex.Message);
            Log.WriteString("\n");
            return;
        }

        Accent = index;
        Log.WriteString("[GlieseOS] accent ");
        Log.WriteString(accent.Name);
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
}
