// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using PegasiOS.Sdk;

namespace About;

/// <summary>
/// About: what the kernel found of the machine it runs on, one row per fact, and how the
/// phone's network is set. The screen is About.xml; this class fills its rows, once. Every
/// value comes from the system, which read the machine's when it started and reads the
/// network's when it is asked: none is copied from the PinePhone's data sheet, so the screen
/// tells a wrong virtual machine from a right one.
/// </summary>
internal static class Program
{
    private const uint MegabytesPerGigabyte = 1024;

    /// <summary>What a row says of a part the system did not find, or of an address the phone does not have.</summary>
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
        App.Find("storage").SetText(disk.Name.Length == 0 ? None : $"{disk.Name} {disk.Megabytes / MegabytesPerGigabyte} GB");

        App.Find("touch").SetText(OrNone(Phone.Pointer));
        App.Find("kernel").SetText(Phone.Kernel);

        // The phone takes its address when something first needs it: here, when nothing was
        // downloaded before About was opened.
        NetworkInfo network = Phone.Network;
        App.Find("network").SetText(OrNone(network.Device));
        App.Find("macAddress").SetText(OrNone(network.MacAddress));
        App.Find("address").SetText(OrNone(network.Address));
        App.Find("subnetMask").SetText(OrNone(network.SubnetMask));
        App.Find("gateway").SetText(OrNone(network.Gateway));
        App.Find("dnsServer").SetText(OrNone(network.DnsServer));
    }

    private static string OrNone(string text)
    {
        return text.Length == 0 ? None : text;
    }
}
