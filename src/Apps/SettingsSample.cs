using System;
using System.Collections.Generic;
using GlieseOS.Layout;

namespace GlieseOS.Apps;

/// <summary>
/// Stands in for Settings' module (PegasiOS, apps/Settings/Program.cs): it fills the pages of
/// Settings.xml and answers their events, as that code does. The settings are the watch's
/// (<see cref="WatchSettings"/>), where the module asks the system. The accent changes the
/// watch at once; the other settings are kept and change nothing else yet (another time zone
/// does not move the watch's clock).
/// </summary>
internal sealed class SettingsSample : IWatchApp
{
    private const string None = "none";

    private const int PersonalizationRow = 0;
    private const int TimeRow = 1;
    private const int NetworkRow = 2;

    /// <summary>The time zones, as their difference with UTC in minutes: the module's own table.</summary>
    private static readonly int[] s_zones =
    [
        -720, -660, -600, -570, -540, -480, -420, -360, -300, -240, -210, -180, -120, -60,
        0, 60, 120, 180, 210, 240, 270, 300, 330, 345, 360, 390, 420, 480, 525, 540, 570,
        600, 630, 660, 720, 765, 780, 840
    ];

    private static readonly string[] s_days = ["Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday"];

    private static readonly string[] s_months =
    [
        "January", "February", "March", "April", "May", "June",
        "July", "August", "September", "October", "November", "December"
    ];

    /// <summary>The name of the page shown, as the layout's id gives it: Back goes from it to the one above.</summary>
    private string _shown = "sections";

    private AppHost? _app;

    public void Start(AppHost app)
    {
        _app = app;

        // The accents are the system's: the grid shows them in its order.
        List<int> colors = [];
        for (int i = 0; i < WatchSettings.AccentCount; i++)
        {
            colors.Add(WatchSettings.AccentColor(i));
        }

        app.Find("accents").SetColors(colors);

        app.On("open", OnOpen);
        app.On("back", OnBack);
        app.On("accent", OnAccent);
        app.On("accent-tiles", () => WatchSettings.AccentTiles = Element("accent-tiles").Checked);
        app.On("wallpaper", () => WatchSettings.Wallpaper = Element("wallpaper").Checked);
        app.On("zones", OnZones);
        app.On("zone", OnZone);
        app.On("clock24", OnClock24);
        app.On("automatic", OnAutomatic);
        app.On("edit-address", () => Edit(0, "address"));
        app.On("edit-subnet-mask", () => Edit(1, "subnet-mask"));
        app.On("edit-gateway", () => Edit(2, "gateway"));
        app.On("edit-dns-server", () => Edit(3, "dns-server"));
        app.On("set-address", () => SetPart(0, "address-field"));
        app.On("set-subnet-mask", () => SetPart(1, "subnet-mask-field"));
        app.On("set-gateway", () => SetPart(2, "gateway-field"));
        app.On("set-dns-server", () => SetPart(3, "dns-server-field"));
        app.MinuteChanged = OnClock;

        ShowSections();
    }

    private WatchElement Element(string id)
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

    private void OnClock24()
    {
        WatchSettings.Clock24 = Element("clock24").Checked;
        FillTime();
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

        WatchSettings.TimeOffset = s_zones[index];
        ShowTime();
    }

    private void OnAutomatic()
    {
        WatchSettings.AutomaticAddress = Element("automatic").Checked;
        FillNetwork();
    }

    /// <summary>A row of an address was tapped: its dialog, with the address the row shows.</summary>
    private void Edit(int part, string name)
    {
        Element($"{name}-field").SetText(WatchSettings.Addresses[part]);
        Element($"{name}-dialog").Show();
    }

    /// <summary>A dialog of an address was accepted: the address is the one its field holds, set by hand.</summary>
    private void SetPart(int part, string field)
    {
        WatchSettings.Addresses[part] = Element(field).GetText().Trim();
        WatchSettings.AutomaticAddress = false;
        FillNetwork();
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
        string clock = WatchSettings.Clock24 ? "24-hour clock" : "12-hour clock";
        List<ListRow> rows =
        [
            new ListRow(RowIcon.Personalization, "Personalization", $"{WatchSettings.AccentName(WatchSettings.Accent)}, {(WatchSettings.Wallpaper ? "picture on Start" : "no picture on Start")}", string.Empty),
            new ListRow(RowIcon.Time, "Date & time", $"{Offset(WatchSettings.TimeOffset)}, {clock}", string.Empty),
            new ListRow(RowIcon.Network, "Network", WatchSettings.AutomaticAddress ? "Automatic address" : $"Address set by hand: {WatchSettings.Addresses[0]}", string.Empty)
        ];

        WatchElement sections = Element("sections-list");
        sections.SetRows(rows);
        sections.SelectedIndex = -1;
        Element("kept").SetText(string.Empty);
        Show("sections");
    }

    private void ShowPersonalization()
    {
        Element("accents").SelectedIndex = WatchSettings.Accent;
        ShowAccentName(WatchSettings.Accent);
        Element("accent-tiles").Checked = WatchSettings.AccentTiles;
        Element("wallpaper").Checked = WatchSettings.Wallpaper;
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
        Element("accent-name").SetText(WatchSettings.AccentName(index));
    }

    private void FillTime()
    {
        DateTime now = DateTime.Now.AddMinutes(WatchSettings.TimeOffset);
        Element("now").SetText(Time(now.Hour, now.Minute, WatchSettings.Clock24));
        Element("today").SetText($"{s_days[(int)now.DayOfWeek]} {now.Day} {s_months[now.Month - 1]} {now.Year}");
        Element("zone").SetText(Offset(WatchSettings.TimeOffset));
        Element("clock24").Checked = WatchSettings.Clock24;
    }

    /// <summary>The zones, each with the time it is there now, and the watch's own chosen and shown.</summary>
    private void FillZones()
    {
        DateTime utc = DateTime.Now;
        int minutes = (utc.Hour * 60) + utc.Minute;

        List<ListRow> rows = [];
        int chosen = -1;
        for (int i = 0; i < s_zones.Length; i++)
        {
            int there = Minutes(minutes + s_zones[i]);
            rows.Add(new ListRow(RowIcon.None, Offset(s_zones[i]), string.Empty, Time(there / 60, there % 60, WatchSettings.Clock24)));
            if (s_zones[i] == WatchSettings.TimeOffset)
            {
                chosen = i;
            }
        }

        WatchElement zones = Element("zones-list");
        zones.SetRows(rows);
        zones.SelectedIndex = chosen;
        if (chosen >= 0)
        {
            zones.ShowRow(chosen);
        }
    }

    private void FillNetwork()
    {
        Element("automatic").Checked = WatchSettings.AutomaticAddress;
        Element("address").SetText(OrNone(WatchSettings.Addresses[0]));
        Element("subnet-mask").SetText(OrNone(WatchSettings.Addresses[1]));
        Element("gateway").SetText(OrNone(WatchSettings.Addresses[2]));
        Element("dns-server").SetText(OrNone(WatchSettings.Addresses[3]));
        Element("network-note").SetText(WatchSettings.AutomaticAddress
            ? "wlan0: a DHCP server gives the address. A tap on a row sets it by hand."
            : "wlan0: the address is set by hand. A tap on a row changes it.");
    }

    private void Show(string name)
    {
        _shown = name;
        Element(name).Show();
        _app?.Log($"page {name}");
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
