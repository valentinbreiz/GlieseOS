// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;

namespace GlieseOS.Sdk;

/// <summary>
/// The phone's settings, its accent, how Start looks, its time zone, its clock and how it
/// takes its network address: the "settings" interface. An app has it when its package.xml
/// asks, with &lt;Uses interface="settings" /&gt;; without it, the app is not loaded.
/// <para>
/// A change is in force when the method returns, and the shell shows it on the next frame. The
/// system keeps the settings on the phone's storage and reads them when the phone starts. The
/// answer of a change says whether it was kept, and a value a setting does not take is
/// answered <see cref="SettingResult.Invalid" />, with nothing changed: no exception.
/// </para>
/// </summary>
public static class Settings
{
    /// <summary>The colors the phone has for its accent, in the order a picker shows them.</summary>
    public static AccentColor[] Accents => SettingsImports.Accents();

    /// <summary>How the phone looks and counts time, now: its accent is a place in <see cref="Accents" />.</summary>
    public static PhoneSettings Current => SettingsImports.Read();

    /// <summary>
    /// How the phone takes its network address now, and the address set by hand, kept while a
    /// server gives one. <see cref="Phone.Network" /> tells the address the phone has.
    /// </summary>
    public static AddressSettings Address => SettingsImports.Address();

    /// <summary>Whether a change is kept: the phone's storage has a volume to keep it on.</summary>
    public static bool Kept => SettingsImports.Kept();

    /// <summary>The accent, by its place in <see cref="Accents" />.</summary>
    public static SettingResult SetAccent(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        return SettingsImports.SetAccent((uint)index);
    }

    /// <summary>Whether every tile of Start takes the accent. The tiles take three colors in turn otherwise.</summary>
    public static SettingResult SetAccentTiles(bool accentTiles)
    {
        return SettingsImports.SetAccentTiles(accentTiles);
    }

    /// <summary>Whether Start shows its picture behind the tiles.</summary>
    public static SettingResult SetWallpaper(bool shown)
    {
        return SettingsImports.SetWallpaper(shown);
    }

    /// <summary>What is behind the time: on a watch's face, and on a phone's Start.</summary>
    public static WallpaperKind Wallpaper => SettingsImports.Wallpaper();

    /// <summary>Another wallpaper. A phone does not take the animated one.</summary>
    public static SettingResult SetWallpaper(WallpaperKind kind)
    {
        return SettingsImports.SetWallpaperKind(kind);
    }

    /// <summary>Where the time comes from.</summary>
    public static TimeSettings Clock => SettingsImports.Clock();

    /// <summary>
    /// Has the system ask the network for the time, or not any more. What is set of the clock
    /// lasts until the system restarts, so the answer is <see cref="SettingResult.NotSaved" />.
    /// </summary>
    public static SettingResult SetAutomaticTime(bool automatic)
    {
        return SettingsImports.SetAutomaticTime(automatic);
    }

    /// <summary>The time by hand, in minutes of the day, in the device's time zone.</summary>
    public static SettingResult SetTime(int minutes)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(minutes);
        return SettingsImports.SetTime((uint)minutes);
    }

    /// <summary>The date by hand.</summary>
    public static SettingResult SetDate(int year, int month, int day)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(year);
        ArgumentOutOfRangeException.ThrowIfNegative(month);
        ArgumentOutOfRangeException.ThrowIfNegative(day);
        return SettingsImports.SetDate((uint)year, (uint)month, (uint)day);
    }

    /// <summary>
    /// The time zone, as its difference with UTC in minutes: a whole number of quarters of an
    /// hour, from -720 (UTC-12:00) to 840 (UTC+14:00).
    /// </summary>
    public static SettingResult SetTimeOffset(int minutes)
    {
        return SettingsImports.SetTimeOffset(minutes);
    }

    /// <summary>Whether the clock counts 24 hours. It counts 12, with AM and PM, otherwise.</summary>
    public static SettingResult SetClock24(bool clock24)
    {
        return SettingsImports.SetClock24(clock24);
    }

    /// <summary>
    /// Has a DHCP server give the phone its address: the address set by hand goes at once, and
    /// the phone asks a server the next time something needs the network.
    /// </summary>
    public static SettingResult SetAutomaticAddress()
    {
        return SettingsImports.SetAutomaticAddress();
    }

    /// <summary>
    /// Gives the phone an address by hand, at once. The address and the subnet mask are IPv4
    /// addresses, four numbers from 0 to 255 with a dot between two, and the mask is ones then
    /// zeros. The gateway and the DNS server are addresses too, or empty for none.
    /// </summary>
    public static SettingResult SetManualAddress(string address, string subnetMask, string gateway, string dnsServer)
    {
        return SettingsImports.SetManualAddress(address, subnetMask, gateway, dnsServer);
    }
}
