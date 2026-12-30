using GlieseOS.Hardware;
using GlieseOS.Network;

namespace GlieseOS.Shell.Watch;

/// <summary>
/// Stands in for About's module (GlieseOS, apps/About/Program.cs): it fills the rows of
/// About.xml. The machine's values are samples: a Pixel Watch 3's as its data sheet gives
/// them, which the kernel does not read from the machine. The battery's and the network's are
/// the watch's own (<see cref="WatchBattery"/>, <see cref="WatchNetwork"/>), and follow it
/// while the screen is open.
/// </summary>
internal sealed class AboutSample : IWatchApp
{
    /// <summary>What a row says of what the watch does not have.</summary>
    private const string None = "none";

    private AppHost? _app;

    public void Start(AppHost app)
    {
        _app = app;
        app.Find("display").Text = $"{app.PanelSize}x{app.PanelSize}";
        app.Find("cpu").Text = "4 cores online";
        app.Find("memory").Text = "2048 MB";
        app.Find("storage").Text = "mmc0 32 GB";
        app.Find("touch").Text = "touchscreen";
        app.Find("kernel").Text = "Cosmos 3.0.109";

        app.BatteryChanged = FillBattery;
        FillBattery();
        app.NetworkChanged = FillNetwork;
        FillNetwork();
    }

    private void FillBattery()
    {
        WatchBatteryStatus? battery = WatchBattery.Status;
        Fill("battery", battery?.PercentText ?? string.Empty);
        Fill("charge", battery?.ChargeText ?? string.Empty);
        Fill("voltage", battery?.VoltageText ?? string.Empty);
        Fill("current", battery?.CurrentText ?? string.Empty);
    }

    private void FillNetwork()
    {
        WatchNetworkStatus network = WatchNetwork.Status;
        bool connected = network.State is not (WatchNetworkState.NoCard or WatchNetworkState.Off);
        Fill("network", connected ? network.Network : "not connected");
        Fill("macAddress", network.MacAddress);
        Fill("address", network.Address);
        Fill("subnetMask", network.SubnetMask);
        Fill("gateway", network.Gateway);
        Fill("dnsServer", network.DnsServer);
    }

    private void Fill(string id, string text)
    {
        _app?.Find(id).Text = text.Length == 0 ? None : text;
    }
}
