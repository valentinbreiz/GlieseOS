// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System.Collections.Generic;
using GlieseOS.Sdk;

namespace SettingsApp;

/// <summary>
/// Settings: the device's accent color and its wallpaper, its time zone and clock, its WiFi, the
/// phone paired with it, and how it takes its network address. The screen is Settings.xml, in
/// pages: the list of the parts of the device that have settings, a page for each, the time zones
/// under Date &amp; time, and under Network the WiFi networks (WifiPage.cs) and the phone
/// (BluetoothPage.cs).
/// Every value comes from the system and goes back to it: a change is in force at once, and
/// the system keeps it on the device's storage.
/// </summary>
internal static class Program
{
    /// <summary>How often the app looks at the clock and at the network, while it is on the screen.</summary>
    private const int LookPeriod = 1000;

    /// <summary>What a row says of an address the device does not have.</summary>
    private const string None = "none";

    /// <summary>What the first page says while a change cannot be kept: the storage has no volume.</summary>
    private const string NoVolumeText = "The device's storage has no volume yet: what is changed here is lost when the device restarts. The Store sets the storage up before its first install.";

    /// <summary>What it says on a device with no disk, which keeps its files in memory: the name the system gives that storage, and the text.</summary>
    private const string MemoryDisk = "memory";
    private const string NoDiskText = "What is changed here lasts until the system restarts: it has no disk to keep it on.";

    /// <summary>What it says once the storage refused to keep a change.</summary>
    private const string RefusedText = "The device's storage refused to keep a change: it is lost when the device restarts.";

    // The rows of the first page, in order.
    private const int PersonalizationRow = 0;
    private const int TimeRow = 1;
    private const int NetworkRow = 2;

    /// <summary>
    /// The time zones people live in, as their difference with UTC in minutes. The device has no
    /// table of the world's zones and their summer times: a zone is its difference with UTC.
    /// </summary>
    private static readonly int[] s_zones =
    [
        -720, -660, -600, -570, -540, -480, -420, -360, -300, -240, -210, -180, -120, -60,
        0, 60, 120, 180, 210, 240, 270, 300, 330, 345, 360, 390, 420, 480, 525, 540, 570,
        600, 630, 660, 720, 765, 780, 840
    ];

    /// <summary>The wallpapers in the order of <see cref="WallpaperKind" />: the name of each, and what it shows.</summary>
    private static readonly string[] s_wallpapers = ["None", "Picture", "Animated"];
    private static readonly string[] s_wallpaperNotes = ["A plain background", "The sky around 51 Pegasi", "Fractals, one after another"];

    private static readonly string[] s_days = ["Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday"];

    private static readonly string[] s_months =
    [
        "January", "February", "March", "April", "May", "June",
        "July", "August", "September", "October", "November", "December"
    ];

    private static Element s_sectionsPage;
    private static Element s_sections;
    private static Element s_kept;

    private static Element s_personalizationPage;
    private static Element s_accents;
    private static Element s_accentName;
    private static Element s_accentTiles;
    private static Element s_wallpaper;
    private static Element s_wallpapersPage;
    private static Element s_wallpapersList;

    private static Element s_timePage;
    private static Element s_now;
    private static Element s_today;
    private static Element s_zone;
    private static Element s_clock24;
    private static Element s_networkTime;
    private static Element s_timeNote;
    private static Element s_zonesPage;
    private static Element s_zonesList;

    private static Element s_networkPage;
    private static Element s_wifiCard;
    private static Element s_wifi;
    private static Element s_bluetoothCard;
    private static Element s_bluetooth;
    private static Element s_automatic;
    private static Element s_address;
    private static Element s_subnetMask;
    private static Element s_gateway;
    private static Element s_dnsServer;
    private static Element s_networkNote;

    private static Element s_notice;

    private static AccentColor[] s_palette = [];

    /// <summary>The name of the page shown, as the layout's id gives it: Back goes from it to the one above.</summary>
    private static string s_shown = "sections";

    /// <summary>The four addresses the network page shows, the ones in force: the address, the mask, the gateway, the DNS server.</summary>
    private static string[] s_addresses = [string.Empty, string.Empty, string.Empty, string.Empty];

    /// <summary>What the pages show and the app does not change itself, as it was last seen.</summary>
    private static string s_seen = string.Empty;

    /// <summary>Whether the storage refused a change while it had a volume.</summary>
    private static bool s_refused;

    /// <summary>What the system calls once, when the app is loaded.</summary>
    public static void Start()
    {
        s_sectionsPage = App.Find("sections");
        s_sections = App.Find("sections-list");
        s_kept = App.Find("kept");
        s_personalizationPage = App.Find("personalization");
        s_accents = App.Find("accents");
        s_accentName = App.Find("accent-name");
        s_accentTiles = App.Find("accent-tiles");
        s_wallpaper = App.Find("wallpaper");
        s_wallpapersPage = App.Find("wallpapers");
        s_wallpapersList = App.Find("wallpapers-list");
        s_timePage = App.Find("time");
        s_now = App.Find("now");
        s_today = App.Find("today");
        s_zone = App.Find("zone");
        s_clock24 = App.Find("clock24");
        s_networkTime = App.Find("network-time");
        s_timeNote = App.Find("time-note");
        s_zonesPage = App.Find("zones");
        s_zonesList = App.Find("zones-list");
        s_networkPage = App.Find("network");
        s_wifiCard = App.Find("wifi-card");
        s_wifi = App.Find("wifi");
        s_bluetoothCard = App.Find("bluetooth-card");
        s_bluetooth = App.Find("bluetooth");
        s_automatic = App.Find("automatic");
        s_address = App.Find("address");
        s_subnetMask = App.Find("subnet-mask");
        s_gateway = App.Find("gateway");
        s_dnsServer = App.Find("dns-server");
        s_networkNote = App.Find("network-note");
        s_notice = App.Find("notice");

        // The accents are the system's: the grid shows them in its order.
        s_palette = Settings.Accents;
        List<int> colors = [];
        for (int i = 0; i < s_palette.Length; i++)
        {
            colors.Add((int)s_palette[i].Color);
        }

        s_accents.SetColors(colors);

        App.On("open", OnOpen);
        App.On("back", OnBack);
        App.On("accent", OnAccent);
        App.On("accent-tiles", OnAccentTiles);
        App.On("wallpapers", OnWallpapers);
        App.On("wallpaper", OnWallpaper);
        App.On("network-time", OnNetworkTime);
        App.On("edit-time", () => EditClock("time", Time((int)Phone.Time.Hour, (int)Phone.Time.Minute, true)));
        App.On("edit-date", () => EditClock("date", $"{TwoDigits((int)Phone.Time.Day)}/{TwoDigits((int)Phone.Time.Month)}/{Phone.Time.Year}"));
        App.On("set-time", OnSetTime);
        App.On("set-date", OnSetDate);
        App.Find("time-field").SetKeys(FieldKeys.Time);
        App.Find("date-field").SetKeys(FieldKeys.Date);
        App.On("zones", OnZones);
        App.On("zone", OnZone);
        App.On("clock24", OnClock24);
        App.On("automatic", OnAutomatic);
        App.On("edit-address", () => Edit(0, "address"));
        App.On("edit-subnet-mask", () => Edit(1, "subnet-mask"));
        App.On("edit-gateway", () => Edit(2, "gateway"));
        App.On("edit-dns-server", () => Edit(3, "dns-server"));
        App.On("set-address", () => SetPart(0, "address-field"));
        App.On("set-subnet-mask", () => SetPart(1, "subnet-mask-field"));
        App.On("set-gateway", () => SetPart(2, "gateway-field"));
        App.On("set-dns-server", () => SetPart(3, "dns-server-field"));
        foreach (string part in (string[])["address", "subnet-mask", "gateway", "dns-server"])
        {
            App.Find($"{part}-field").SetKeys(FieldKeys.Address);
        }

        App.On("wifi", ShowWifi);
        WifiPage.Start();
        App.On("bluetooth", ShowBluetooth);
        BluetoothPage.Start();
        App.Every(LookPeriod, OnLook);

        ShowSections();
    }

    /// <summary>A row of the first page was tapped: its page.</summary>
    private static void OnOpen()
    {
        switch (s_sections.SelectedIndex)
        {
            case PersonalizationRow:
                ShowPersonalization();
                break;
            case TimeRow:
                ShowTime();
                break;
            case NetworkRow:
                ShowNetwork();
                break;
        }
    }

    /// <summary>Back: the page above the one shown, and from the first page the screen the app was opened from.</summary>
    private static void OnBack()
    {
        if (s_shown == "sections")
        {
            App.Leave();
        }
        else if (s_shown == "zones")
        {
            ShowTime();
        }
        else if (s_shown == "wallpapers")
        {
            ShowPersonalization();
        }
        else if (s_shown == "wifi-page")
        {
            WifiPage.Leave();
            ShowNetwork();
        }
        else if (s_shown == "bluetooth-page")
        {
            BluetoothPage.Leave();
            ShowNetwork();
        }
        else
        {
            ShowSections();
        }
    }

    private static void OnAccent()
    {
        int index = s_accents.SelectedIndex;
        if (index < 0)
        {
            return;
        }

        Tell(Settings.SetAccent(index));
        ShowAccentName(index);
    }

    private static void OnAccentTiles()
    {
        Tell(Settings.SetAccentTiles(s_accentTiles.Checked));
    }

    /// <summary>The wallpaper's row was tapped: the ones there are, the device's chosen.</summary>
    private static void OnWallpapers()
    {
        List<ListRow> rows = [];
        for (int i = 0; i < s_wallpapers.Length; i++)
        {
            rows.Add(new ListRow(RowIcon.None, s_wallpapers[i], s_wallpaperNotes[i], string.Empty));
        }

        s_wallpapersList.SetRows(rows);
        s_wallpapersList.SelectedIndex = (int)Settings.Wallpaper;
        Show(s_wallpapersPage, "wallpapers");
    }

    /// <summary>A wallpaper was tapped: the system takes it, and the page of what is personal comes back.</summary>
    private static void OnWallpaper()
    {
        int index = s_wallpapersList.SelectedIndex;
        if (index >= 0)
        {
            Tell(Settings.SetWallpaper((WallpaperKind)index));
            ShowPersonalization();
        }
    }

    /// <summary>The switch of the network's time was turned.</summary>
    private static void OnNetworkTime()
    {
        Settings.SetAutomaticTime(s_networkTime.Checked);
        FillTime();
    }

    /// <summary>The time's row, or the date's, was tapped: its field opens empty, over what the clock says now.</summary>
    /// <param name="name">The name of the dialog and of its field, before their ends.</param>
    /// <param name="now">The clock's time, as it is typed there.</param>
    private static void EditClock(string name, string now)
    {
        Element field = App.Find($"{name}-field");
        field.SetText(string.Empty);
        field.SetHint(now);
        App.Find($"{name}-dialog").Show();
    }

    private static void OnSetTime()
    {
        string typed = App.Find("time-field").GetText().Trim();
        if (typed.Length == 0)
        {
            // Accepted with nothing typed: the clock is right as it is.
            return;
        }

        int[]? parts = Numbers(typed, ':', 2);
        if (parts is null || parts[0] > 23 || parts[1] > 59)
        {
            NoticeOfTime($"'{typed}' is not a time: the hours from 0 to 23, then the minutes, as 18:42.");
            return;
        }

        Settings.SetTime((parts[0] * 60) + parts[1]);
        FillTime();
    }

    private static void OnSetDate()
    {
        string typed = App.Find("date-field").GetText().Trim();
        if (typed.Length == 0)
        {
            return;
        }

        int[]? parts = Numbers(typed, '/', 3);
        if (parts is null || Settings.SetDate(parts[2], parts[1], parts[0]) == SettingResult.Invalid)
        {
            NoticeOfTime($"'{typed}' is not a date the clock takes: the day, the month, then the year, as 26/12/2026.");
            return;
        }

        FillTime();
    }

    /// <summary>The whole numbers of a text, a separator between two. Null when it holds something else.</summary>
    private static int[]? Numbers(string text, char separator, int count)
    {
        string[] parts = text.Split(separator);
        if (parts.Length != count)
        {
            return null;
        }

        int[] numbers = new int[count];
        for (int i = 0; i < count; i++)
        {
            if (parts[i].Length is 0 or > 4)
            {
                return null;
            }

            foreach (char digit in parts[i])
            {
                if (digit is < '0' or > '9')
                {
                    return null;
                }

                numbers[i] = (numbers[i] * 10) + (digit - '0');
            }
        }

        return numbers;
    }

    private static void OnClock24()
    {
        Tell(Settings.SetClock24(s_clock24.Checked));
        FillTime();
    }

    /// <summary>The time zone's row was tapped: the zones, the device's own chosen and shown.</summary>
    private static void OnZones()
    {
        FillZones();
        Show(s_zonesPage, "zones");
    }

    /// <summary>A zone was tapped: the device takes it, and the page of the date and the time comes back.</summary>
    private static void OnZone()
    {
        int index = s_zonesList.SelectedIndex;
        if (index < 0 || index >= s_zones.Length)
        {
            return;
        }

        Tell(Settings.SetTimeOffset(s_zones[index]));
        ShowTime();
    }

    /// <summary>
    /// The switch of the automatic address was turned. Turned off, the device keeps the
    /// address it has as one set by hand, or takes the one set before, and none when it has
    /// neither: the switch goes back on and the user is told to set one.
    /// </summary>
    private static void OnAutomatic()
    {
        if (s_automatic.Checked)
        {
            Tell(Settings.SetAutomaticAddress());
            FillNetwork();
            return;
        }

        AddressSettings kept = Settings.Address;
        string[] wanted = kept.Address.Length > 0
            ? [kept.Address, kept.SubnetMask, kept.Gateway, kept.DnsServer]
            : s_addresses;
        if (wanted[0].Length == 0 || Settings.SetManualAddress(wanted[0], wanted[1], wanted[2], wanted[3]) == SettingResult.Invalid)
        {
            s_automatic.Checked = true;
            Notice("The device has no address to keep. Tap IP address to set one by hand.");
            return;
        }

        FillNetwork();
    }

    /// <summary>A row of an address was tapped: its dialog, with the address the row shows.</summary>
    /// <param name="part">Which of the four addresses.</param>
    /// <param name="name">The name of the row, of its dialog and of its field, before their ends.</param>
    private static void Edit(int part, string name)
    {
        App.Find($"{name}-field").SetText(s_addresses[part]);
        App.Find($"{name}-dialog").Show();
    }

    /// <summary>
    /// A dialog of an address was accepted: the device takes the four addresses by hand, the
    /// one typed and the three the page shows.
    /// </summary>
    private static void SetPart(int part, string field)
    {
        string[] wanted = [s_addresses[0], s_addresses[1], s_addresses[2], s_addresses[3]];
        wanted[part] = App.Find(field).GetText().Trim();

        SettingResult result = Settings.SetManualAddress(wanted[0], wanted[1], wanted[2], wanted[3]);
        if (result == SettingResult.Invalid)
        {
            Notice(Refusal(wanted, part));
            return;
        }

        Tell(result);
        FillNetwork();
    }

    /// <summary>The clock, the network or where the time comes from changed: what shows them, on the page shown.</summary>
    private static void OnLook()
    {
        LinkInfo link = Phone.Link;
        TimeSettings clock = Settings.Clock;
        WifiStatus wifi = Wifi.Status;
        string seen = $"{Phone.Time.Minute} {(int)link.State} {link.Name} {link.Problem} {Phone.Network.Address} {clock.Server} {clock.Automatic} {(int)wifi.State} {wifi.Name} {(int)Bluetooth.Status.State}";
        if (seen == s_seen)
        {
            return;
        }

        s_seen = seen;
        switch (s_shown)
        {
            case "sections":
                FillSections();
                break;
            case "time":
                FillTime();
                break;
            case "zones":
                FillZones();
                break;
            case "network":
                FillNetwork();
                break;
        }
    }

    private static void ShowSections()
    {
        FillSections();
        ShowKept();
        Show(s_sectionsPage, "sections");
    }

    private static void FillSections()
    {
        PhoneSettings settings = Settings.Current;
        string accent = settings.Accent < s_palette.Length ? s_palette[settings.Accent].Name : string.Empty;
        string clock = settings.Clock24 ? "24-hour clock" : "12-hour clock";
        string wallpaper = Settings.Wallpaper switch
        {
            WallpaperKind.Picture => "with a picture",
            WallpaperKind.Animated => "with fractals",
            _ => "no wallpaper"
        };

        List<ListRow> rows =
        [
            new ListRow(RowIcon.Personalization, "Personalization", $"{accent}, {wallpaper}", string.Empty),
            new ListRow(RowIcon.Time, "Date & time", $"{Offset(settings.TimeOffset)}, {clock}", string.Empty),
            new ListRow(RowIcon.Network, "Network", NetworkInShort(Phone.Link), string.Empty)
        ];
        s_sections.SetRows(rows);
        s_sections.SelectedIndex = -1;
    }

    private static void ShowPersonalization()
    {
        PhoneSettings settings = Settings.Current;
        s_accents.SelectedIndex = (int)settings.Accent;
        ShowAccentName((int)settings.Accent);
        s_accentTiles.Checked = settings.AccentTiles;
        s_wallpaper.SetText(s_wallpapers[(int)Settings.Wallpaper]);
        Show(s_personalizationPage, "personalization");
    }

    private static void ShowTime()
    {
        FillTime();
        Show(s_timePage, "time");
    }

    private static void ShowNetwork()
    {
        FillNetwork();
        Show(s_networkPage, "network");
    }

    /// <summary>The WiFi's row was tapped: the networks around.</summary>
    private static void ShowWifi()
    {
        WifiPage.Open();
        Show(App.Find("wifi-page"), "wifi-page");
    }

    /// <summary>The Bluetooth's row was tapped: the phone paired with the device.</summary>
    private static void ShowBluetooth()
    {
        BluetoothPage.Open();
        Show(App.Find("bluetooth-page"), "bluetooth-page");
    }

    private static void ShowAccentName(int index)
    {
        s_accentName.SetText(index >= 0 && index < s_palette.Length ? s_palette[index].Name : string.Empty);
    }

    private static void FillTime()
    {
        PhoneSettings settings = Settings.Current;
        LocalTime now = Phone.Time;
        s_now.SetText(Time((int)now.Hour, (int)now.Minute, settings.Clock24));
        s_today.SetText($"{s_days[now.Weekday % 7]} {now.Day} {s_months[(now.Month + 11) % 12]} {now.Year}");
        s_zone.SetText(Offset(settings.TimeOffset));
        s_clock24.Checked = settings.Clock24;

        TimeSettings clock = Settings.Clock;
        s_networkTime.Checked = clock.Automatic;
        s_timeNote.SetText(clock.Automatic
            ? clock.FromNetwork ? $"The time is from {clock.Server}. A tap on a row sets it by hand." : "No time server has answered yet: the system asks again. A tap on a row sets the time by hand."
            : clock.ByHand ? "The time is set by hand, until the system restarts." : "The system does not ask for the time any more. A tap on a row sets it by hand.");
    }

    /// <summary>The zones, each with the time it is there now, and the device's own chosen and shown.</summary>
    private static void FillZones()
    {
        PhoneSettings settings = Settings.Current;
        LocalTime now = Phone.Time;
        int utc = Minutes((int)now.Hour * 60 + (int)now.Minute - settings.TimeOffset);

        List<ListRow> rows = [];
        int chosen = -1;
        for (int i = 0; i < s_zones.Length; i++)
        {
            int there = Minutes(utc + s_zones[i]);
            rows.Add(new ListRow(RowIcon.None, Offset(s_zones[i]), string.Empty, Time(there / 60, there % 60, settings.Clock24)));
            if (s_zones[i] == settings.TimeOffset)
            {
                chosen = i;
            }
        }

        s_zonesList.SetRows(rows);
        s_zonesList.SelectedIndex = chosen;
        if (chosen >= 0)
        {
            s_zonesList.ShowRow(chosen);
        }
    }

    /// <summary>
    /// The network's page: whether a server gives the address, the four addresses, and how the
    /// device is on its network. The four are the ones it has, or the ones set by hand.
    /// </summary>
    private static void FillNetwork()
    {
        AddressSettings settings = Settings.Address;
        LinkInfo link = Phone.Link;
        NetworkInfo network = Phone.Network;
        s_addresses = settings.Automatic
            ? [network.Address, network.SubnetMask, network.Gateway, network.DnsServer]
            : [settings.Address, settings.SubnetMask, settings.Gateway, settings.DnsServer];
        s_automatic.Checked = settings.Automatic;

        // A device with no WiFi has a card of another kind, or none.
        WifiStatus wifi = Wifi.Status;
        if (wifi.State == WifiState.Absent)
        {
            s_wifiCard.Hide();
        }
        else
        {
            s_wifiCard.Show();
        }

        s_wifi.SetText(wifi.State switch
        {
            WifiState.On => wifi.Name,
            WifiState.Joining => "Connecting...",
            _ => "Not connected"
        });

        BluetoothStatus bluetooth = Bluetooth.Status;
        if (bluetooth.State == BluetoothState.Absent)
        {
            s_bluetoothCard.Hide();
        }
        else
        {
            s_bluetoothCard.Show();
        }

        s_bluetooth.SetText(BluetoothPage.InShort(bluetooth));
        s_address.SetText(s_addresses[0].Length > 0 ? s_addresses[0] : IsConnected(link) ? "none yet" : "not connected");
        s_subnetMask.SetText(OrNone(s_addresses[1]));
        s_gateway.SetText(OrNone(s_addresses[2]));
        s_dnsServer.SetText(OrNone(s_addresses[3]));
        s_networkNote.SetText(NetworkInFull(link, settings, network.Address));
    }

    private static bool IsConnected(LinkInfo link)
    {
        return link.State is not (LinkState.NoCard or LinkState.Off);
    }

    /// <summary>How the device is on its network, for the row that leads to the page.</summary>
    private static string NetworkInShort(LinkInfo link)
    {
        return link.State switch
        {
            LinkState.On => link.Name,
            LinkState.Asking or LinkState.NoAddress => "No IP address",
            _ => "Not connected"
        };
    }

    /// <summary>The same for the page itself: which network, why none, and where the address comes from.</summary>
    private static string NetworkInFull(LinkInfo link, AddressSettings settings, string address)
    {
        if (!IsConnected(link))
        {
            string where = link.Name.Length == 0 ? "Not connected" : $"Not connected to {link.Name}";
            string why = link.Problem.Length > 0 ? link.Problem : link.State == LinkState.NoCard ? "no network card was found" : "its link is down";
            string end = why.EndsWith('?') ? string.Empty : ".";
            return settings.Automatic ? $"{where}: {why}{end}" : $"{where}: {why}{end} The address set by hand is not in use.";
        }

        string connected = $"Connected to {link.Name}.";
        if (!settings.Automatic)
        {
            return address == settings.Address
                ? $"{connected} The address is set by hand. A tap on a row changes it."
                : $"{connected} The address set by hand is not in use yet.";
        }

        return link.State switch
        {
            LinkState.On => $"{connected} A DHCP server gave the address. A tap on a row sets it by hand.",
            LinkState.NoAddress => $"{connected} No DHCP server gave an address: the system asks again. A tap on IP address sets one by hand.",
            _ => $"{connected} The system is asking a DHCP server for an address."
        };
    }

    private static void Show(Element page, string name)
    {
        s_shown = name;
        page.Show();
        App.Log($"page {name}");
    }

    /// <summary>Notes a change that was not kept: the first page says so. The rest of the time a change shows on the screen itself.</summary>
    private static void Tell(SettingResult result)
    {
        if (result == SettingResult.NotSaved)
        {
            s_refused |= Settings.Kept;
            ShowKept();
        }
    }

    /// <summary>What the first page says of what is kept: nothing while every change is.</summary>
    private static void ShowKept()
    {
        s_kept.SetText(!Settings.Kept ? Phone.Disk.Name == MemoryDisk ? NoDiskText : NoVolumeText : s_refused ? RefusedText : string.Empty);
    }

    /// <summary>Why the device did not take the four addresses, the one just typed being at the place <paramref name="part" />.</summary>
    private static string Refusal(string[] wanted, int part)
    {
        if (wanted[0].Length == 0 || wanted[1].Length == 0)
        {
            return "The device needs an IP address and a subnet mask to have an address set by hand.";
        }

        return part == 1
            ? $"'{wanted[part]}' is not a subnet mask: four numbers from 0 to 255 with a dot between two, ones then zeros, as 255.255.255.0."
            : $"'{wanted[part]}' is not an address the device takes: four numbers from 0 to 255, with a dot between two.";
    }

    private static void NoticeOfTime(string text)
    {
        Element notice = App.Find("time-notice");
        notice.SetText(text);
        notice.Show();
    }

    private static void Notice(string text)
    {
        s_notice.SetText(text);
        s_notice.Show();
    }

    /// <summary>A difference with UTC as people write it: "UTC+01:00", "UTC-03:30", "UTC".</summary>
    private static string Offset(int minutes)
    {
        if (minutes == 0)
        {
            return "UTC";
        }

        int whole = minutes < 0 ? -minutes : minutes;
        return $"UTC{(minutes < 0 ? '-' : '+')}{TwoDigits(whole / 60)}:{TwoDigits(whole % 60)}";
    }

    /// <summary>A time of the day as the clock writes it: "09:41", or "9:41 AM".</summary>
    private static string Time(int hour, int minute, bool clock24)
    {
        if (clock24)
        {
            return $"{TwoDigits(hour)}:{TwoDigits(minute)}";
        }

        int twelve = hour % 12;
        return $"{(twelve == 0 ? 12 : twelve)}:{TwoDigits(minute)} {(hour < 12 ? "AM" : "PM")}";
    }

    /// <summary>Minutes of a day, from 0 to 1439, whatever day the count went into.</summary>
    private static int Minutes(int minutes)
    {
        const int Day = 24 * 60;
        return ((minutes % Day) + Day) % Day;
    }

    private static string TwoDigits(int value)
    {
        return value < 10 ? $"0{value}" : value.ToString();
    }

    private static string OrNone(string text)
    {
        return text.Length == 0 ? None : text;
    }
}
