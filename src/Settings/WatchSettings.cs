using System;
using Aura.UI.Touch;
using Cosmos.Kernel.System.Diagnostics;
using GlieseOS.Network;
using GlieseOS.Shell.Watch;
using GlieseOS.Timekeeping;

namespace GlieseOS.Settings;

/// <summary>
/// The settings of the system (<see cref="SystemSettings"/>) as the watch's own screens change
/// them: each is in force on the watch at once. The accent paints the skin's pictures, the time
/// zone and the way the hours are counted are every clock's (<see cref="SystemClock"/>), and
/// the watch takes the address on its network (<see cref="WatchNetwork"/>).
/// </summary>
internal static class WatchSettings
{
    private static SystemSettings? s_settings;

    private static SystemSettings Settings => s_settings ?? throw new InvalidOperationException("The settings were not read yet.");

    /// <summary>The accent, as its place in <see cref="Aura.UI.Touch.Accent.Palette"/>.</summary>
    public static int Accent => Settings.AccentIndex;

    /// <summary>Whether every app of the list is in the accent. They take three colors in turn otherwise.</summary>
    public static bool AccentTiles
    {
        get => Settings.AccentTiles;
        set => Settings.SetAccentTiles(value);
    }

    /// <summary>What the face shows behind the time, once it comes back. It lasts until the watch restarts.</summary>
    public static FaceWallpaper Wallpaper { get; private set; }

    /// <summary>The time zone, as its difference with UTC in minutes.</summary>
    public static int TimeOffset => Settings.TimeOffset;

    /// <summary>Whether the clock counts 24 hours. It counts 12, with AM and PM, otherwise.</summary>
    public static bool Clock24 => Settings.Clock24;

    /// <summary>How the watch takes its network address. What it has is <see cref="WatchNetwork.Status"/>'s to say.</summary>
    public static AddressSettings Address => Settings.Address;

    /// <summary>Takes the settings the kernel read, and puts them in force. Call it once the skin is loaded.</summary>
    public static void Use(SystemSettings settings)
    {
        s_settings = settings;
        if (settings.AccentIndex != 0)
        {
            Paint(settings.Accent);
        }

        if (!settings.Address.Automatic)
        {
            WatchNetwork.Use(settings.Address);
        }
    }

    /// <summary>Gives the watch another accent. It keeps the one it had when the skin could not be painted.</summary>
    public static void SetAccent(int index)
    {
        if (index >= 0 && index < Aura.UI.Touch.Accent.Palette.Length && index != Accent && Paint(Aura.UI.Touch.Accent.Palette[index]))
        {
            Settings.SetAccent(index);
        }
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
        Settings.SetTimeOffset(minutes);
        SystemClock.WriteToLog();
    }

    /// <summary>Has every clock of the watch count 24 hours, or 12.</summary>
    public static void SetClock24(bool clock24)
    {
        Settings.SetClock24(clock24);
        SystemClock.WriteToLog();
    }

    /// <summary>Has a DHCP server give the watch its address. The one set by hand is kept for the next time.</summary>
    public static void SetAutomaticAddress()
    {
        if (!Address.Automatic)
        {
            Take(new AddressSettings(true, Address.Address, Address.SubnetMask, Address.Gateway, Address.DnsServer));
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

        Take(new AddressSettings(false, address, subnetMask, gateway, dnsServer));
        return true;
    }

    private static void Take(AddressSettings address)
    {
        Settings.SetAddress(address);
        WatchNetwork.Use(address);
    }

    private static bool Paint(Accent accent)
    {
        try
        {
            Theme.UseAccent(accent);
            return true;
        }
        catch (Exception ex)
        {
            Log.WriteString($"[GlieseOS] accent failed: {ex.Message}\n");
            return false;
        }
    }
}
