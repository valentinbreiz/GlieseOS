using System;
using System.Collections.Generic;
using Aura.UI.Screens;
using Aura.UI.Touch;
using GlieseOS.Network;
using GlieseOS.Settings;
using GlieseOS.Timekeeping;

namespace GlieseOS.Shell.Watch;

/// <summary>
/// Stands in for Settings' module (GlieseOS, apps/Settings/Program.cs): it fills the pages of
/// Settings.xml and answers their events, as that code does. The settings are the watch's
/// (<see cref="WatchSettings"/>), where the module asks the system, and the watch takes each
/// at once. The time and the date are the network's or set by hand here
/// (<see cref="SystemClock"/>), and the face has a wallpaper (<see cref="FaceWallpaper"/>), which
/// the phone's Settings does not have. The page of the network says how the watch is on it at that
/// moment (<see cref="WatchNetwork"/>), and follows it while it is shown.
/// </summary>
internal sealed class SettingsSample : IWatchApp
{
    private const string None = "none";

    private const int PersonalizationRow = 0;
    private const int TimeRow = 1;
    private const int NetworkRow = 2;

    /// <summary>The places of the four addresses in <see cref="_addresses"/>.</summary>
    private const int AddressPart = 0;
    private const int MaskPart = 1;
    private const int GatewayPart = 2;
    private const int DnsPart = 3;

    /// <summary>The time zones, as their difference with UTC in minutes: the module's own table.</summary>
    private static readonly int[] s_zones =
    [
        -720, -660, -600, -570, -540, -480, -420, -360, -300, -240, -210, -180, -120, -60,
        0, 60, 120, 180, 210, 240, 270, 300, 330, 345, 360, 390, 420, 480, 525, 540, 570,
        600, 630, 660, 720, 765, 780, 840
    ];

    /// <summary>The wallpapers in the order of their rows, which is <see cref="FaceWallpaper"/>'s: the name of each, and what it shows.</summary>
    private static readonly string[] s_wallpapers = ["None", "Picture", "Animated"];
    private static readonly string[] s_wallpaperNotes = ["A black dial", "The sky around 51 Pegasi", "Fractals, one after another"];

    private static readonly string[] s_days = ["Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday"];

    private static readonly string[] s_months =
    [
        "January", "February", "March", "April", "May", "June",
        "July", "August", "September", "October", "November", "December"
    ];

    /// <summary>The name of the page shown, as the layout's id gives it: Back goes from it to the one above.</summary>
    private string _shown = "sections";

    /// <summary>The address, the mask, the gateway and the DNS server the network's page shows, each empty for none.</summary>
    private string[] _addresses = [string.Empty, string.Empty, string.Empty, string.Empty];

    private AppHost? _app;

    public void Start(AppHost app)
    {
        _app = app;

        // The accents are the system's: the grid shows them in its order.
        List<int> colors = [];
        for (int i = 0; i < Accent.Palette.Length; i++)
        {
            colors.Add(Accent.Palette[i].Rgb);
        }

        app.Find("accents").SetColors(colors);

        app.On("open", OnOpen);
        app.On("back", OnBack);
        app.On("accent", OnAccent);
        app.On("accent-tiles", () => WatchSettings.AccentTiles = Element("accent-tiles").IsChecked);
        app.On("wallpapers", OnWallpapers);
        app.On("wallpaper", OnWallpaper);
        app.On("network-time", OnNetworkTime);
        app.On("zones", OnZones);
        app.On("zone", OnZone);
        app.On("clock24", OnClock24);
        AddClockField("time", FieldKeys.Time, now => ClockText.Digits(now.Hour, now.Minute, true), OnSetTime);
        AddClockField("date", FieldKeys.Date, ClockText.TypedDate, OnSetDate);
        app.On("automatic", OnAutomatic);
        AddPart(AddressPart, "address");
        AddPart(MaskPart, "subnet-mask");
        AddPart(GatewayPart, "gateway");
        AddPart(DnsPart, "dns-server");
        app.MinuteChanged = OnClock;
        app.NetworkChanged = OnNetwork;

        ShowSections();
    }

    private ScreenElement Element(string id)
    {
        AppHost app = _app ?? throw new InvalidOperationException("Settings was not started.");
        return app.Find(id);
    }

    /// <summary>A row of the first page was tapped: its page.</summary>
    private void OnOpen()
    {
        switch (Element("sections-list").SelectedIndex)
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
    private void OnBack()
    {
        if (_shown == "sections")
        {
            _app?.Leave();
        }
        else if (_shown == "zones")
        {
            ShowTime();
        }
        else if (_shown == "wallpapers")
        {
            ShowPersonalization();
        }
        else
        {
            ShowSections();
        }
    }

    private void OnAccent()
    {
        int index = Element("accents").SelectedIndex;
        if (index < 0)
        {
            return;
        }

        // The grid and the name say the accent the watch has, which is the one tapped unless
        // the watch could not take it.
        WatchSettings.SetAccent(index);
        Element("accents").SelectedIndex = WatchSettings.Accent;
        ShowAccentName(WatchSettings.Accent);
    }

    /// <summary>The wallpaper's row was tapped: the wallpapers, the face's own chosen.</summary>
    private void OnWallpapers()
    {
        List<ListRow> rows = [];
        for (int i = 0; i < s_wallpapers.Length; i++)
        {
            rows.Add(new ListRow(RowIcon.None, s_wallpapers[i], s_wallpaperNotes[i], string.Empty));
        }

        ScreenElement list = Element("wallpapers-list");
        list.SetRows(rows);
        list.SelectedIndex = (int)WatchSettings.Wallpaper;
        Show("wallpapers");
    }

    /// <summary>A wallpaper was tapped: the face takes it, and the page of what is personal comes back.</summary>
    private void OnWallpaper()
    {
        int index = Element("wallpapers-list").SelectedIndex;
        if (index < 0 || index >= s_wallpapers.Length)
        {
            return;
        }

        WatchSettings.SetWallpaper((FaceWallpaper)index);
        ShowPersonalization();
    }

    /// <summary>The switch of the network's time was turned.</summary>
    private void OnNetworkTime()
    {
        SystemClock.SetAutomatic(Element("network-time").IsChecked);
        FillTime();
    }

    private void OnClock24()
    {
        WatchSettings.SetClock24(Element("clock24").IsChecked);
        FillTime();
    }

    /// <summary>Has the row and the dialog of the time or of the date answer: the field opens empty, over what the clock says now.</summary>
    /// <param name="name">The name of the dialog and of its field, before their ends.</param>
    /// <param name="write">Writes the clock's time the way it is typed.</param>
    /// <param name="set">Takes what was typed.</param>
    private void AddClockField(string name, FieldKeys keys, Func<DateTime, string> write, Action<string> set)
    {
        ScreenElement field = Element($"{name}-field");
        field.Keys = keys;
        _app?.On($"edit-{name}", () =>
        {
            field.Text = string.Empty;
            field.Hint = write(SystemClock.Now);
            Element($"{name}-dialog").Visible = true;
        });
        _app?.On($"set-{name}", () =>
        {
            // Accepted with nothing typed: the clock is right as it is.
            string typed = field.Text;
            if (typed.Length != 0)
            {
                set(typed);
                FillTime();
            }
        });
    }

    private void OnSetTime(string typed)
    {
        if (ClockText.TryReadTime(typed, out int minutes))
        {
            SystemClock.SetTime(minutes);
            return;
        }

        Notice("time-notice", $"'{typed}' is not a time: the hours from 0 to 23, then two digits for the minutes, as 18:42.");
    }

    private void OnSetDate(string typed)
    {
        if (ClockText.TryReadDate(typed, out DateTime date))
        {
            SystemClock.SetDate(date);
            return;
        }

        Notice("time-notice", $"'{typed}' is not a date: the day, the month, then the year from {ClockText.FirstYear} to {ClockText.LastYear}, as 26/12/2026.");
    }

    /// <summary>The time zone's row was tapped: the zones, the watch's own chosen and shown.</summary>
    private void OnZones()
    {
        FillZones();
        Show("zones");
    }

    /// <summary>A zone was tapped: the watch takes it, and the page of the date and the time comes back.</summary>
    private void OnZone()
    {
        int index = Element("zones-list").SelectedIndex;
        if (index < 0 || index >= s_zones.Length)
        {
            return;
        }

        WatchSettings.SetTimeOffset(s_zones[index]);
        ShowTime();
    }

    /// <summary>
    /// The switch of the automatic address was turned. Turned off, the watch takes the address
    /// set by hand before, or keeps the one it has as one set by hand; when it has neither,
    /// the switch goes back on and the user is told to set one.
    /// </summary>
    private void OnAutomatic()
    {
        if (Element("automatic").IsChecked)
        {
            WatchSettings.SetAutomaticAddress();
            FillNetwork();
            return;
        }

        AddressSettings kept = WatchSettings.Address;
        string[] wanted = kept.Address.Length != 0 ? PartsOf(kept) : _addresses;
        if (!Take(wanted))
        {
            Element("automatic").IsChecked = true;
            Notice("notice", "The watch has no address to keep. Tap IP address to set one by hand.");
        }
    }

    /// <summary>Has the row and the dialog of one of the four addresses answer, and gives the dialog's field its keys.</summary>
    /// <param name="part">Which of the four.</param>
    /// <param name="name">The name of the row, of its dialog and of its field, before their ends.</param>
    private void AddPart(int part, string name)
    {
        ScreenElement field = Element($"{name}-field");
        field.Keys = FieldKeys.Address;
        _app?.On($"edit-{name}", () =>
        {
            field.Text = _addresses[part];
            Element($"{name}-dialog").Visible = true;
        });
        _app?.On($"set-{name}", () => SetPart(part, field.Text));
    }

    /// <summary>
    /// A dialog of an address was accepted: the watch takes the four addresses by hand, the
    /// one typed and the three the page shows. An address typed while the watch has none gets
    /// the usual mask, or it could never be set: each of the two would wait for the other.
    /// </summary>
    private void SetPart(int part, string typed)
    {
        string[] wanted = [_addresses[AddressPart], _addresses[MaskPart], _addresses[GatewayPart], _addresses[DnsPart]];
        wanted[part] = typed;
        if (part == AddressPart && wanted[MaskPart].Length == 0)
        {
            wanted[MaskPart] = AddressSettings.UsualMask;
        }

        if (!Take(wanted))
        {
            Notice("notice", Refusal(wanted, part));
        }
    }

    /// <summary>Has the watch take four addresses by hand.</summary>
    /// <returns>False when they are none it can take.</returns>
    private bool Take(string[] wanted)
    {
        if (!WatchSettings.SetManualAddress(wanted[AddressPart], wanted[MaskPart], wanted[GatewayPart], wanted[DnsPart]))
        {
            return false;
        }

        FillNetwork();
        return true;
    }

    /// <summary>Opens one of the dialogs that only tell, with what it says.</summary>
    private void Notice(string id, string text)
    {
        ScreenElement notice = Element(id);
        notice.Text = text;
        notice.Visible = true;
    }

    /// <summary>Why the watch did not take the four addresses, the one just typed being that one.</summary>
    private static string Refusal(string[] wanted, int part)
    {
        if (wanted[AddressPart].Length == 0 || wanted[MaskPart].Length == 0)
        {
            return "The watch needs an IP address and a subnet mask to have an address set by hand.";
        }

        return part == MaskPart
            ? $"'{wanted[part]}' is not a subnet mask: four numbers from 0 to 255 with a dot between two, ones then zeros, as {AddressSettings.UsualMask}."
            : $"'{wanted[part]}' is not an address the watch takes: four numbers from 0 to 255, with a dot between two, that name one machine.";
    }

    private static string[] PartsOf(AddressSettings setting)
    {
        return [setting.Address, setting.SubnetMask, setting.Gateway, setting.DnsServer];
    }

    /// <summary>The watch's place on its network changed: what shows it, on the page shown.</summary>
    private void OnNetwork()
    {
        if (_shown == "sections")
        {
            FillSections();
        }
        else if (_shown == "network")
        {
            FillNetwork();
        }
    }

    /// <summary>The clock moved: the rows that show it, on the page shown.</summary>
    private void OnClock()
    {
        if (_shown == "time")
        {
            FillTime();
        }
        else if (_shown == "zones")
        {
            FillZones();
        }
    }

    private void ShowSections()
    {
        FillSections();
        Element("kept").Text = string.Empty;
        Show("sections");
    }

    private void FillSections()
    {
        string clock = WatchSettings.Clock24 ? "24-hour clock" : "12-hour clock";
        List<ListRow> rows =
        [
            new ListRow(RowIcon.Personalization, "Personalization", $"{Accent.Palette[WatchSettings.Accent].Name}, {WallpaperInShort(WatchSettings.Wallpaper)}", string.Empty),
            new ListRow(RowIcon.Time, "Date & time", $"{ClockText.Offset(WatchSettings.TimeOffset)}, {clock}", string.Empty),
            new ListRow(RowIcon.Network, "Network", NetworkInShort(WatchNetwork.Status), string.Empty)
        ];

        ScreenElement sections = Element("sections-list");
        sections.SetRows(rows);
        sections.SelectedIndex = -1;
    }

    private void ShowPersonalization()
    {
        Element("accents").SelectedIndex = WatchSettings.Accent;
        ShowAccentName(WatchSettings.Accent);
        Element("accent-tiles").IsChecked = WatchSettings.AccentTiles;
        Element("wallpaper").Text = s_wallpapers[(int)WatchSettings.Wallpaper];
        Show("personalization");
    }

    private void ShowTime()
    {
        FillTime();
        Show("time");
    }

    private void ShowNetwork()
    {
        FillNetwork();
        Show("network");
    }

    private void ShowAccentName(int index)
    {
        Element("accent-name").Text = Accent.Palette[index].Name;
    }

    private void FillTime()
    {
        DateTime now = SystemClock.Now;
        Element("now").Text = ClockText.Time(now.Hour, now.Minute, WatchSettings.Clock24);
        Element("today").Text = $"{s_days[(int)now.DayOfWeek]} {now.Day} {s_months[now.Month - 1]} {now.Year}";
        Element("zone").Text = ClockText.Offset(WatchSettings.TimeOffset);
        Element("clock24").IsChecked = WatchSettings.Clock24;
        Element("network-time").IsChecked = SystemClock.IsAutomatic;
        Element("time-note").Text = TimeInFull();
    }

    /// <summary>Where the time comes from, for the page that sets it.</summary>
    private static string TimeInFull()
    {
        if (SystemClock.IsAutomatic)
        {
            return SystemClock.IsFromNetwork
                ? $"The time is from {SystemClock.Server}. A tap on a row sets it by hand."
                : "No time server has answered yet: the watch asks again. A tap on a row sets the time by hand.";
        }

        return SystemClock.IsSetByHand
            ? "The time is set by hand, until the watch restarts."
            : "The watch does not ask for the time any more. A tap on a row sets it by hand.";
    }

    private static string WallpaperInShort(FaceWallpaper wallpaper)
    {
        return wallpaper switch
        {
            FaceWallpaper.Picture => "with a picture",
            FaceWallpaper.Animated => "with fractals",
            _ => "no wallpaper",
        };
    }

    /// <summary>The zones, each with the time it is there now, and the watch's own chosen and shown.</summary>
    private void FillZones()
    {
        DateTime utc = SystemClock.Utc;
        int minutes = (utc.Hour * 60) + utc.Minute;

        List<ListRow> rows = [];
        int chosen = -1;
        for (int i = 0; i < s_zones.Length; i++)
        {
            int there = Minutes(minutes + s_zones[i]);
            rows.Add(new ListRow(RowIcon.None, ClockText.Offset(s_zones[i]), string.Empty, ClockText.Time(there / 60, there % 60, WatchSettings.Clock24)));
            if (s_zones[i] == WatchSettings.TimeOffset)
            {
                chosen = i;
            }
        }

        ScreenElement zones = Element("zones-list");
        zones.SetRows(rows);
        zones.SelectedIndex = chosen;
        if (chosen >= 0)
        {
            zones.ShowRow(chosen);
        }
    }

    /// <summary>
    /// The network's page: whether a server gives the address, the four addresses, and how the
    /// watch is on its network. The four are the ones a server gave, or the ones set by hand;
    /// the note says when the watch does not have them.
    /// </summary>
    private void FillNetwork()
    {
        AddressSettings setting = WatchSettings.Address;
        WatchNetworkStatus network = WatchNetwork.Status;

        // An address set by hand is not one a server gave: until it is let go, there is none.
        bool given = network.Setting.Automatic;
        _addresses = !setting.Automatic ? PartsOf(setting)
            : given ? [network.Address, network.SubnetMask, network.Gateway, network.DnsServer]
            : [string.Empty, string.Empty, string.Empty, string.Empty];

        Element("automatic").IsChecked = setting.Automatic;
        Element("address").Text = _addresses[AddressPart].Length != 0 ? _addresses[AddressPart]
            : IsConnected(network) ? "none yet"
            : "not connected";
        Element("subnet-mask").Text = OrNone(_addresses[MaskPart]);
        Element("gateway").Text = OrNone(_addresses[GatewayPart]);
        Element("dns-server").Text = OrNone(_addresses[DnsPart]);
        Element("network-note").Text = NetworkInFull(network, setting);
    }

    private static bool IsConnected(WatchNetworkStatus network)
    {
        return network.State is not (WatchNetworkState.NoCard or WatchNetworkState.Off);
    }

    /// <summary>How the watch is on its network, for the row that leads to the page.</summary>
    private static string NetworkInShort(WatchNetworkStatus network)
    {
        return network.State switch
        {
            WatchNetworkState.On => network.Network,
            WatchNetworkState.Asking or WatchNetworkState.NoAddress => "No IP address",
            _ => "Not connected",
        };
    }

    /// <summary>The same for the page itself: which network, why none, and where the address comes from.</summary>
    private static string NetworkInFull(WatchNetworkStatus network, AddressSettings setting)
    {
        if (!IsConnected(network))
        {
            string where = network.Network.Length == 0 ? "Not connected" : $"Not connected to {network.Network}";
            string why = network.Problem.Length != 0 ? network.Problem
                : network.State == WatchNetworkState.NoCard ? "no network card was found"
                : "its link is down";
            string end = why.EndsWith('?') ? string.Empty : ".";
            return setting.Automatic ? $"{where}: {why}{end}" : $"{where}: {why}{end} The address set by hand is not in use.";
        }

        string connected = $"Connected to {network.Network}.";
        if (!setting.Automatic)
        {
            return network.State == WatchNetworkState.On && ReferenceEquals(network.Setting, setting)
                ? $"{connected} The address is set by hand, until the watch restarts. A tap on a row changes it."
                : $"{connected} The address set by hand is not in use yet.";
        }

        return network.State switch
        {
            WatchNetworkState.On when network.Setting.Automatic => $"{connected} A DHCP server gave the address. A tap on a row sets it by hand.",
            WatchNetworkState.NoAddress => $"{connected} No DHCP server gave an address: the watch asks again. A tap on IP address sets one by hand.",
            _ => $"{connected} The watch is asking a DHCP server for an address.",
        };
    }

    private void Show(string name)
    {
        _shown = name;
        Element(name).Visible = true;
        _app?.Log($"page {name}");
    }

    /// <summary>Minutes of a day, from 0 to 1439, whatever day the count went into.</summary>
    private static int Minutes(int minutes)
    {
        const int Day = 24 * 60;
        return ((minutes % Day) + Day) % Day;
    }

    private static string OrNone(string text)
    {
        return text.Length == 0 ? None : text;
    }
}
