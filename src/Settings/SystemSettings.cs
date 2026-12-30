// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;
using System.Text;
using Aura.UI.Touch;
using Cosmos.Kernel.System.Diagnostics;
using GlieseOS.Hardware;
using GlieseOS.Storage;

namespace GlieseOS.Settings;

/// <summary>
/// The device's settings: its accent, how Start looks, its clock and how it takes its network
/// address. The kernel reads them from the device's storage when it starts, and writes them
/// there each time one changes, in <see cref="FilePath"/>: a line a setting, its name, "="
/// and its value. A storage with no volume keeps nothing, and the device then has its own until
/// it restarts.
/// <para>
/// What the settings change is not done here. The shell reads them at the end of each pass in
/// which <see cref="Revision"/> moved (the accent, Start, the clock), and the network takes an
/// address when its setting changes.
/// </para>
/// </summary>
internal sealed class SystemSettings
{
    /// <summary>Where the settings are kept on the device's storage.</summary>
    public const string FilePath = "/System/Settings.txt";

    /// <summary>The difference with UTC the device can take, in minutes: UTC-12:00 to UTC+14:00.</summary>
    public const int MinTimeOffset = -12 * 60;

    public const int MaxTimeOffset = 14 * 60;

    /// <summary>A time zone's difference with UTC is a whole number of quarters of an hour.</summary>
    public const int TimeOffsetStep = 15;

    private const string Folder = "/System";

    /// <summary>The largest settings file the kernel reads: far more than its ten lines.</summary>
    private const int MaxFileBytes = 4096;

    private const string Automatic = "automatic";
    private const string Manual = "manual";

    /// <summary>What the file says of the wallpaper. It said "true" or "false" before the animated one.</summary>
    private const string None = "none";
    private const string Picture = "picture";
    private const string Animated = "animated";

    private readonly IFileStore _storage;
    private readonly DeviceForm _form;

    /// <summary>Moves each time a setting changes: the shell compares it with the one it last read.</summary>
    public int Revision { get; private set; }

    /// <summary>The accent, as its place in <see cref="Accent.Palette"/>.</summary>
    public int AccentIndex { get; private set; }

    public Accent Accent => Accent.Palette[AccentIndex];

    /// <summary>Whether every tile of Start takes the accent. The tiles take three colors in turn otherwise.</summary>
    public bool AccentTiles { get; private set; }

    /// <summary>What is behind the time, on a watch's face and on a phone's Start.</summary>
    public WallpaperKind Wallpaper { get; private set; } = WallpaperKind.Picture;

    /// <summary>The difference between the device's time and UTC, in minutes: 60 for UTC+01:00.</summary>
    public int TimeOffset { get; private set; }

    /// <summary>Whether the clock counts 24 hours. It counts 12, with AM and PM, otherwise.</summary>
    public bool Clock24 { get; private set; } = true;

    /// <summary>How the device takes its network address.</summary>
    public AddressSettings Address { get; private set; } = AddressSettings.Default;

    /// <summary>Whether a change is kept: the storage has a volume to keep it on.</summary>
    public bool Kept => _storage.State == StorageState.Ready && _storage is not MemoryStore;

    private SystemSettings(IFileStore storage, DeviceForm form)
    {
        _storage = storage;
        _form = form;
    }

    /// <summary>
    /// The settings the device's storage keeps, or the device's own for each one it does not: when
    /// the storage has no volume, no file, or a line the kernel does not read.
    /// </summary>
    /// <param name="form">What the device is: a watch's apps are in the accent and its face is plain, unless a kept setting says otherwise.</param>
    public static SystemSettings Load(IFileStore storage, DeviceForm form)
    {
        SystemSettings settings = new(storage, form)
        {
            AccentTiles = form == DeviceForm.Watch,
            Wallpaper = form == DeviceForm.Watch ? WallpaperKind.None : WallpaperKind.Picture
        };
        if (storage.State != StorageState.Ready)
        {
            Report("the device's own: the storage has no volume");
            return settings;
        }

        FileResult result = storage.ReadFile(FilePath, MaxFileBytes, out byte[] bytes);
        if (result == FileResult.NotFound)
        {
            Report("the device's own: none kept yet");
            return settings;
        }

        if (result != FileResult.Done)
        {
            Report($"the device's own: {FilePath} was not read ({result})");
            return settings;
        }

        settings.Read(Encoding.UTF8.GetString(bytes));
        Report($"read {FilePath}: accent {settings.Accent.Name}, time offset {settings.TimeOffset}, address {(settings.Address.Automatic ? Automatic : Manual)}");
        return settings;
    }

    /// <summary>Whether a difference with UTC, in minutes, is one the device takes.</summary>
    public static bool IsTimeOffset(int minutes)
    {
        return minutes >= MinTimeOffset && minutes <= MaxTimeOffset && minutes % TimeOffsetStep == 0;
    }

    public SettingResult SetAccent(int index)
    {
        if (index < 0 || index >= Accent.Palette.Length)
        {
            return SettingResult.Invalid;
        }

        Changed(AccentIndex != index);
        AccentIndex = index;
        return Save($"accent {Accent.Name}");
    }

    public SettingResult SetAccentTiles(bool accentTiles)
    {
        Changed(AccentTiles != accentTiles);
        AccentTiles = accentTiles;
        return Save($"accent tiles {OnOff(accentTiles)}");
    }

    /// <summary>What is behind the time. A phone does not take the animated one.</summary>
    public SettingResult SetWallpaper(WallpaperKind wallpaper)
    {
        if (!Takes(wallpaper))
        {
            return SettingResult.Invalid;
        }

        Changed(Wallpaper != wallpaper);
        Wallpaper = wallpaper;
        return Save($"wallpaper {wallpaper}");
    }

    public SettingResult SetTimeOffset(int minutes)
    {
        if (!IsTimeOffset(minutes))
        {
            return SettingResult.Invalid;
        }

        Changed(TimeOffset != minutes);
        TimeOffset = minutes;
        return Save($"time offset {minutes}");
    }

    public SettingResult SetClock24(bool clock24)
    {
        Changed(Clock24 != clock24);
        Clock24 = clock24;
        return Save($"clock {(clock24 ? "24" : "12")}");
    }

    /// <summary>
    /// How the device takes its address. The network is told by the caller: this keeps the
    /// setting. One set by hand must be valid (<see cref="AddressSettings.IsValidManual"/>).
    /// </summary>
    public SettingResult SetAddress(AddressSettings address)
    {
        if (!address.Automatic && !AddressSettings.IsValidManual(address.Address, address.SubnetMask, address.Gateway, address.DnsServer))
        {
            return SettingResult.Invalid;
        }

        Changed(true);
        Address = address;
        return Save(address.Automatic ? "address automatic" : $"address {address.Address}");
    }

    private void Changed(bool changed)
    {
        if (changed)
        {
            Revision++;
        }
    }

    /// <summary>Writes the settings on the device's storage, in a folder of the system that is made the first time.</summary>
    private SettingResult Save(string change)
    {
        if (!Kept)
        {
            Report(_storage is MemoryStore ? $"{change}, until a restart: the storage is the memory" : $"{change}, not kept: the storage has no volume");
            return SettingResult.NotSaved;
        }

        byte[] bytes = Encoding.UTF8.GetBytes(Format());
        FileResult result = _storage.WriteFile(FilePath, bytes);
        if (result == FileResult.NotFound)
        {
            FileResult folder = _storage.CreateFolder(Folder);
            result = folder is FileResult.Done or FileResult.AlreadyExists ? _storage.WriteFile(FilePath, bytes) : folder;
        }

        if (result != FileResult.Done)
        {
            Report($"{change}, not kept: {FilePath} was not written ({result})");
            return SettingResult.NotSaved;
        }

        Report($"{change}, kept");
        return SettingResult.Saved;
    }

    private string Format()
    {
        StringBuilder text = new();
        text.Append("# GlieseOS's settings. The device writes this file each time one changes, and reads it when it starts.\n");
        text.Append($"accent={Accent.Name}\n");
        text.Append($"accent-tiles={Flag(AccentTiles)}\n");
        text.Append($"wallpaper={Wallpaper switch { WallpaperKind.Picture => Picture, WallpaperKind.Animated => Animated, _ => None }}\n");
        text.Append($"time-offset={TimeOffset}\n");
        text.Append($"clock={(Clock24 ? "24" : "12")}\n");
        text.Append($"address={(Address.Automatic ? Automatic : Manual)}\n");
        text.Append($"ip={Address.Address}\n");
        text.Append($"subnet-mask={Address.SubnetMask}\n");
        text.Append($"gateway={Address.Gateway}\n");
        text.Append($"dns-server={Address.DnsServer}\n");
        return text.ToString();
    }

    /// <summary>
    /// Takes the settings a file holds. A line the kernel does not read, a name it does not
    /// know and a value a setting does not take leave the setting as it was, with a line in
    /// the log.
    /// </summary>
    private void Read(string text)
    {
        bool automatic = true;
        string address = string.Empty;
        string subnetMask = string.Empty;
        string gateway = string.Empty;
        string dnsServer = string.Empty;

        string[] lines = text.Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].Trim();
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            int equals = line.IndexOf('=');
            string name = equals < 0 ? line : line.Substring(0, equals);
            string value = equals < 0 ? string.Empty : line.Substring(equals + 1);
            bool known = true;
            switch (name)
            {
                case "accent":
                    int accent = Accent.Find(value);
                    known = accent >= 0;
                    AccentIndex = known ? accent : AccentIndex;
                    break;
                case "accent-tiles":
                    known = TryFlag(value, out bool accentTiles);
                    AccentTiles = known ? accentTiles : AccentTiles;
                    break;
                case "wallpaper":
                    known = TryWallpaper(value, out WallpaperKind wallpaper) && Takes(wallpaper);
                    Wallpaper = known ? wallpaper : Wallpaper;
                    break;
                case "time-offset":
                    known = int.TryParse(value, out int offset) && IsTimeOffset(offset);
                    TimeOffset = known ? offset : TimeOffset;
                    break;
                case "clock":
                    known = value is "24" or "12";
                    Clock24 = known ? value == "24" : Clock24;
                    break;
                case "address":
                    known = value is Automatic or Manual;
                    automatic = !known || value == Automatic;
                    break;
                case "ip":
                    address = value;
                    break;
                case "subnet-mask":
                    subnetMask = value;
                    break;
                case "gateway":
                    gateway = value;
                    break;
                case "dns-server":
                    dnsServer = value;
                    break;
                default:
                    known = false;
                    break;
            }

            if (!known)
            {
                Report($"{FilePath}, line {i + 1}: '{line}' is not read");
            }
        }

        // An address set by hand that is not one leaves the device asking a server.
        if (!automatic && !AddressSettings.IsValidManual(address, subnetMask, gateway, dnsServer))
        {
            Report($"{FilePath}: the address set by hand is not one, the device asks a server");
            automatic = true;
        }

        Address = new AddressSettings(automatic, address, subnetMask, gateway, dnsServer);
    }

    private bool Takes(WallpaperKind wallpaper)
    {
        return wallpaper is WallpaperKind.None or WallpaperKind.Picture || (wallpaper == WallpaperKind.Animated && _form == DeviceForm.Watch);
    }

    private static bool TryWallpaper(string text, out WallpaperKind wallpaper)
    {
        wallpaper = text switch
        {
            Picture or "true" => WallpaperKind.Picture,
            Animated => WallpaperKind.Animated,
            _ => WallpaperKind.None
        };
        return wallpaper != WallpaperKind.None || text is None or "false";
    }

    private static string Flag(bool value)
    {
        return value ? "true" : "false";
    }

    private static string OnOff(bool value)
    {
        return value ? "on" : "off";
    }

    private static bool TryFlag(string text, out bool value)
    {
        value = text == "true";
        return text is "true" or "false";
    }

    private static void Report(string text)
    {
        Log.WriteString("[GlieseOS] settings: ");
        Log.WriteString(text);
        Log.WriteString("\n");
    }
}
