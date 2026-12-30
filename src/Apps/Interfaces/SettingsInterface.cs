// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;
using Aura.UI.Touch;
using GlieseOS.Apps.Abi;
using GlieseOS.Network;
using GlieseOS.Settings;
using GlieseOS.Timekeeping;
using GlieseOS.Wasm;

namespace GlieseOS.Apps.Interfaces;

/// <summary>
/// The "settings" interface: the device's settings, read and changed. A change is in force when
/// the function returns, or on the next frame for what the shell draws, and is kept on the
/// phone's storage when it has a volume. A value a setting does not take is answered
/// <see cref="SettingResult.Invalid"/> and changes nothing: it is not a mistake of the app,
/// which goes on.
/// </summary>
internal static class SettingsInterface
{
    public const string Name = "settings";

    // An accent as the world's record lays it in the app's memory: name (an address and a
    // length), color.
    private const int AccentSize = 12;
    private const int AccentAlignment = 4;
    private const int AccentNameOffset = 0;
    private const int AccentColorOffset = 8;

    // The settings: accent, accent-tiles, wallpaper, time-offset, clock24.
    private const int SettingsSize = 16;
    private const int SettingsAccentOffset = 0;
    private const int SettingsAccentTilesOffset = 4;
    private const int SettingsWallpaperOffset = 5;
    private const int SettingsTimeOffsetOffset = 8;
    private const int SettingsClock24Offset = 12;

    // The clock: automatic, from-network, by-hand, server.
    private const int ClockSize = 12;
    private const int ClockAutomaticOffset = 0;
    private const int ClockFromNetworkOffset = 1;
    private const int ClockByHandOffset = 2;
    private const int ClockServerOffset = 4;

    private const int MinutesPerDay = 24 * 60;

    // How the device takes its address: automatic, then four texts (an address and a length
    // each).
    private const int AddressSize = 36;
    private const int AddressAutomaticOffset = 0;
    private const int AddressAddressOffset = 4;
    private const int AddressSubnetMaskOffset = 12;
    private const int AddressGatewayOffset = 20;
    private const int AddressDnsServerOffset = 28;

    /// <param name="settings">The device's settings.</param>
    /// <param name="network">The device's network, which takes an address when its setting changes.</param>
    /// <param name="writer">Writes what a function returns into the app's memory.</param>
    public static WasmImports Create(SystemSettings settings, INetwork network, AppWriter writer)
    {
        WasmImports imports = new(AppAbi.Interface(Name));

        // accents(result), read(result) and address(result): what they return is written at
        // "result".
        imports.AddAction("accents", 1, (memory, arguments) => WriteAccents(writer, arguments[0]));
        imports.AddAction("read", 1, (memory, arguments) => WriteSettings(settings, writer, arguments[0]));
        imports.AddAction("address", 1, (memory, arguments) => WriteAddress(settings.Address, writer, arguments[0]));

        // kept(): whether a change is kept, the storage having a volume.
        imports.AddFunction("kept", 0, (memory, arguments) => settings.Kept ? 1 : 0);

        // The changes: a result each, as its place in the enum.
        imports.AddFunction("set-accent", 1, (memory, arguments) => (int)settings.SetAccent(arguments[0]));
        imports.AddFunction("set-accent-tiles", 1, (memory, arguments) => (int)settings.SetAccentTiles(arguments[0] != 0));
        imports.AddFunction("set-wallpaper", 1, (memory, arguments) => (int)settings.SetWallpaper(arguments[0] != 0 ? WallpaperKind.Picture : WallpaperKind.None));
        imports.AddFunction("wallpaper", 0, (memory, arguments) => (int)settings.Wallpaper);
        imports.AddFunction("set-wallpaper-kind", 1, (memory, arguments) => (int)settings.SetWallpaper((WallpaperKind)arguments[0]));

        // The clock is the kernel's, and what is set of it lasts until the device restarts.
        imports.AddAction("clock", 1, (memory, arguments) => WriteClock(writer, arguments[0]));
        imports.AddFunction("set-automatic-time", 1, (memory, arguments) =>
        {
            SystemClock.SetAutomatic(arguments[0] != 0);
            return (int)SettingResult.NotSaved;
        });
        imports.AddFunction("set-time", 1, (memory, arguments) => (int)SetTime(arguments[0]));
        imports.AddFunction("set-date", 3, (memory, arguments) => (int)SetDate(arguments[0], arguments[1], arguments[2]));
        imports.AddFunction("set-time-offset", 1, (memory, arguments) => (int)settings.SetTimeOffset(arguments[0]));
        imports.AddFunction("set-clock24", 1, (memory, arguments) => (int)settings.SetClock24(arguments[0] != 0));
        imports.AddFunction("set-automatic-address", 0, (memory, arguments) =>
            (int)SetAddress(settings, network, new AddressSettings(true, settings.Address.Address, settings.Address.SubnetMask, settings.Address.Gateway, settings.Address.DnsServer)));

        // set-manual-address(address, length, subnet mask, length, gateway, length, DNS server, length).
        imports.AddFunction("set-manual-address", 8, (memory, arguments) => (int)SetAddress(
            settings,
            network,
            new AddressSettings(
                false,
                AppReader.Read(memory, arguments[0], arguments[1], "settings.set-manual-address"),
                AppReader.Read(memory, arguments[2], arguments[3], "settings.set-manual-address"),
                AppReader.Read(memory, arguments[4], arguments[5], "settings.set-manual-address"),
                AppReader.Read(memory, arguments[6], arguments[7], "settings.set-manual-address"))));
        return imports;
    }

    /// <summary>Keeps how the device takes its address, and has the network take it, once the setting is accepted.</summary>
    private static SettingResult SetAddress(SystemSettings settings, INetwork network, AddressSettings address)
    {
        SettingResult result = settings.SetAddress(address);
        if (result != SettingResult.Invalid)
        {
            network.UseAddress(address);
        }

        return result;
    }

    private static SettingResult SetTime(int minutes)
    {
        if (minutes is < 0 or >= MinutesPerDay)
        {
            return SettingResult.Invalid;
        }

        SystemClock.SetTime(minutes);
        return SettingResult.NotSaved;
    }

    private static SettingResult SetDate(int year, int month, int day)
    {
        if (year is < ClockText.FirstYear or > ClockText.LastYear || month is < 1 or > 12 || day < 1 || day > DateTime.DaysInMonth(year, month))
        {
            return SettingResult.Invalid;
        }

        SystemClock.SetDate(new DateTime(year, month, day));
        return SettingResult.NotSaved;
    }

    private static int WriteClock(AppWriter writer, int result)
    {
        const string Function = "settings.clock";

        writer.Require(result, ClockSize, Function);
        writer.WriteBoolean(result + ClockAutomaticOffset, SystemClock.IsAutomatic, Function);
        writer.WriteBoolean(result + ClockFromNetworkOffset, SystemClock.IsFromNetwork, Function);
        writer.WriteBoolean(result + ClockByHandOffset, SystemClock.IsSetByHand, Function);
        writer.WriteText(result + ClockServerOffset, SystemClock.Server, Function);
        return 0;
    }

    private static int WriteAccents(AppWriter writer, int result)
    {
        const string Function = "settings.accents";

        writer.Require(result, 2 * sizeof(int), Function);
        Accent[] palette = Accent.Palette;
        int list = writer.Allocate(AccentAlignment, palette.Length * AccentSize, Function);
        for (int i = 0; i < palette.Length; i++)
        {
            int record = list + (i * AccentSize);
            writer.WriteText(record + AccentNameOffset, palette[i].Name, Function);
            writer.WriteInt32(record + AccentColorOffset, palette[i].Rgb, Function);
        }

        writer.WriteList(result, list, palette.Length, Function);
        return 0;
    }

    private static int WriteSettings(SystemSettings settings, AppWriter writer, int result)
    {
        const string Function = "settings.read";

        writer.Require(result, SettingsSize, Function);
        writer.WriteInt32(result + SettingsAccentOffset, settings.AccentIndex, Function);
        writer.WriteBoolean(result + SettingsAccentTilesOffset, settings.AccentTiles, Function);
        writer.WriteBoolean(result + SettingsWallpaperOffset, settings.Wallpaper != WallpaperKind.None, Function);
        writer.WriteInt32(result + SettingsTimeOffsetOffset, settings.TimeOffset, Function);
        writer.WriteBoolean(result + SettingsClock24Offset, settings.Clock24, Function);
        return 0;
    }

    private static int WriteAddress(AddressSettings address, AppWriter writer, int result)
    {
        const string Function = "settings.address";

        writer.Require(result, AddressSize, Function);
        writer.WriteBoolean(result + AddressAutomaticOffset, address.Automatic, Function);
        writer.WriteText(result + AddressAddressOffset, address.Address, Function);
        writer.WriteText(result + AddressSubnetMaskOffset, address.SubnetMask, Function);
        writer.WriteText(result + AddressGatewayOffset, address.Gateway, Function);
        writer.WriteText(result + AddressDnsServerOffset, address.DnsServer, Function);
        return 0;
    }
}
