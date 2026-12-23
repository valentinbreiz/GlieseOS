namespace GlieseOS.Apps;

/// <summary>
/// Stands in for About's module (PegasiOS, apps/About/Program.cs): it fills the rows of
/// About.xml, once. The values are samples: the machine's are a Pixel Watch 3's as its data
/// sheet gives them, which the kernel does not read from the machine, and the network's are
/// made up, since the watch has no network yet.
/// </summary>
internal sealed class AboutSample : IWatchApp
{
    public void Start(AppHost app)
    {
        app.Find("display").SetText($"{app.PanelSize}x{app.PanelSize}");
        app.Find("cpu").SetText("4 cores online");
        app.Find("memory").SetText("2048 MB");
        app.Find("storage").SetText("mmc0 32 GB");
        app.Find("touch").SetText("touchscreen");
        app.Find("kernel").SetText("Cosmos 3.0.105");

        app.Find("network").SetText("wlan0");
        app.Find("macAddress").SetText("02:00:00:41:9A:07");
        app.Find("address").SetText("192.168.1.42");
        app.Find("subnetMask").SetText("255.255.255.0");
        app.Find("gateway").SetText("192.168.1.1");
        app.Find("dnsServer").SetText("192.168.1.1");
    }
}
