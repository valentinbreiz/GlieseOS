// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using GlieseOS.Sdk;

namespace About;

/// <summary>
/// About: what the kernel found of the machine it runs on, one row per fact, its battery
/// when it has one, and how its network is set. The screen is About.xml; this class fills its
/// rows, and those of the battery and of the network again as they change. Every value comes
/// from the system: none is copied from a data sheet, so the screen tells a wrong virtual
/// machine from a right one.
/// </summary>
internal static class Program
{
    private const uint MegabytesPerGigabyte = 1024;

    /// <summary>How often the battery and the network are read again, in milliseconds.</summary>
    private const int FollowPeriod = 2000;

    /// <summary>What a row says of a part the system did not find, or of an address the device does not have.</summary>
    private const string None = "none";

    /// <summary>What the system calls once, when the app is loaded.</summary>
    public static void Start()
    {
        PanelInfo panel = Phone.Panel;
        string size = $"{panel.Width}x{panel.Height}";
        App.Find("display").SetText(panel.Display.Length == 0 ? size : $"{size} {panel.Display}");

        int cores = Phone.Cores;
        App.Find("cpu").SetText(cores == 1 ? "1 core online" : $"{cores} cores online");
        App.Find("memory").SetText($"{Phone.Ram} MB");

        DiskInfo disk = Phone.Disk;
        App.Find("storage").SetText(disk.Name.Length == 0 ? None : disk.Megabytes < MegabytesPerGigabyte ? $"{disk.Name} {disk.Megabytes} MB" : $"{disk.Name} {disk.Megabytes / MegabytesPerGigabyte} GB");

        App.Find("touch").SetText(OrNone(Phone.Pointer));
        App.Find("kernel").SetText(Phone.Kernel);

        Follow();
        App.Every(FollowPeriod, Follow);
    }

    /// <summary>The battery and the network, which change while the screen is open.</summary>
    private static void Follow()
    {
        BatteryInfo battery = Phone.Battery;
        if (battery.Present)
        {
            App.Find("battery").SetText($"{battery.Percent}%");
            App.Find("charge").SetText(Charge(battery.Charge));
            uint hundredths = (battery.Millivolts + 5) / 10;
            App.Find("voltage").SetText($"{hundredths / 100}.{TwoDigits(hundredths % 100)} V");
            App.Find("current").SetText(Current(battery.Milliamperes));
            App.Find("battery-card").Show();
        }

        LinkInfo link = Phone.Link;
        NetworkInfo network = Phone.Network;
        App.Find("network").SetText(link.State is LinkState.NoCard ? None : link.State is LinkState.Off ? "not connected" : OrNone(link.Name));
        App.Find("macAddress").SetText(OrNone(network.MacAddress));
        App.Find("address").SetText(OrNone(network.Address));
        App.Find("subnetMask").SetText(OrNone(network.SubnetMask));
        App.Find("gateway").SetText(OrNone(network.Gateway));
        App.Find("dnsServer").SetText(OrNone(network.DnsServer));
    }

    private static string Charge(ChargeState state)
    {
        return state switch
        {
            ChargeState.OffCharger => "off the charger",
            ChargeState.Charging => "charging",
            ChargeState.Full => "full",
            _ => "not charging"
        };
    }

    /// <summary>"110 mA out", or "340 mA in" when the battery is charged.</summary>
    private static string Current(int milliamperes)
    {
        return milliamperes == 0 ? "0 mA" : milliamperes < 0 ? $"{-milliamperes} mA in" : $"{milliamperes} mA out";
    }

    private static string TwoDigits(uint value)
    {
        return value < 10 ? $"0{value}" : value.ToString();
    }

    private static string OrNone(string text)
    {
        return text.Length == 0 ? None : text;
    }
}
