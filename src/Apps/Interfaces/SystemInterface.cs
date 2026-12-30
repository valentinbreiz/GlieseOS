// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;
using GlieseOS.Apps.Abi;
using GlieseOS.Hardware;
using GlieseOS.Network;
using GlieseOS.Settings;
using GlieseOS.Wasm;

namespace GlieseOS.Apps.Interfaces;

/// <summary>
/// The "system" interface: what any app may know of the device it runs on. Its clock and the
/// date and time in its time zone, what the kernel found of the machine when it started, and
/// how its network is set.
/// </summary>
internal static class SystemInterface
{
    public const string Name = "system";

    // A panel as the world's record lays it in the app's memory: width, height, display (an
    // address and a length).
    private const int PanelWidthOffset = 0;
    private const int PanelHeightOffset = 4;
    private const int PanelDisplayOffset = 8;

    // A disk: name (an address and a length), megabytes.
    private const int DiskNameOffset = 0;
    private const int DiskMegabytesOffset = 8;

    // A network: device, MAC address, address, subnet mask, gateway, DNS server, each a text
    // (an address and a length).
    private const int NetworkDeviceOffset = 0;
    private const int NetworkMacAddressOffset = 8;
    private const int NetworkAddressOffset = 16;
    private const int NetworkSubnetMaskOffset = 24;
    private const int NetworkGatewayOffset = 32;
    private const int NetworkDnsServerOffset = 40;
    private const int NetworkSize = 48;

    // A battery: present, percent, charge, millivolts, milliamperes.
    private const int BatteryPresentOffset = 0;
    private const int BatteryPercentOffset = 4;
    private const int BatteryChargeOffset = 8;
    private const int BatteryMillivoltsOffset = 12;
    private const int BatteryMilliamperesOffset = 16;
    private const int BatterySize = 20;

    // A link: state, name, problem.
    private const int LinkStateOffset = 0;
    private const int LinkNameOffset = 4;
    private const int LinkProblemOffset = 12;
    private const int LinkSize = 20;

    // A date and a time: year, month, day, hour, minute, second, weekday, a number each.
    private const int TimeFields = 7;

    /// <param name="facts">What the kernel found of the machine.</param>
    /// <param name="network">The device's network, for how it is set.</param>
    /// <param name="uptime">Milliseconds since the kernel started.</param>
    /// <param name="time">The date and the time it is, in the device's time zone.</param>
    /// <param name="settings">The device's settings, for how its clock counts.</param>
    /// <param name="writer">Writes what a function returns into the app's memory.</param>
    public static WasmImports Create(MachineFacts facts, INetwork network, Func<long> uptime, Func<DateTime> time, SystemSettings settings, AppWriter writer)
    {
        WasmImports imports = new(AppAbi.Interface(Name));

        // uptime(): milliseconds since the kernel started. It wraps after 49 days.
        imports.AddFunction("uptime", 0, (memory, arguments) => (int)uptime());

        // time(result): the record is written at "result".
        imports.AddAction("time", 1, (memory, arguments) => WriteTime(time(), writer, arguments[0]));

        // time-offset() and clock24(): how the clock counts, which only "settings" changes.
        imports.AddFunction("time-offset", 0, (memory, arguments) => settings.TimeOffset);
        imports.AddFunction("clock24", 0, (memory, arguments) => settings.Clock24 ? 1 : 0);

        // panel(result) and disk(result): the record is written at "result".
        imports.AddAction("panel", 1, (memory, arguments) => WritePanel(facts, writer, arguments[0]));
        imports.AddAction("disk", 1, (memory, arguments) => WriteDisk(facts, writer, arguments[0]));

        imports.AddFunction("cores", 0, (memory, arguments) => facts.Cores);
        imports.AddFunction("ram", 0, (memory, arguments) => facts.RamMegabytes);

        // pointer(result) and kernel(result): the text's address and its length are written
        // at "result".
        imports.AddAction("pointer", 1, (memory, arguments) => WriteText(writer, arguments[0], facts.Pointer, "system.pointer"));
        imports.AddAction("kernel", 1, (memory, arguments) => WriteText(writer, arguments[0], facts.Kernel, "system.kernel"));

        // network(result): the record is written at "result". It is read when the app asks,
        // and the device may wait for a DHCP server the first time.
        imports.AddAction("network", 1, (memory, arguments) => WriteNetwork(network, writer, arguments[0]));

        // form(): a watch or a phone, as its place in the enum. battery(result) and link(result):
        // the record is written at "result", as things are at that moment.
        imports.AddFunction("form", 0, (memory, arguments) => (int)facts.Form);
        imports.AddAction("battery", 1, (memory, arguments) => WriteBattery(writer, arguments[0]));
        imports.AddAction("link", 1, (memory, arguments) => WriteLink(network.ReadLink(), writer, arguments[0]));
        return imports;
    }

    private static int WritePanel(MachineFacts facts, AppWriter writer, int result)
    {
        const string Function = "system.panel";

        writer.WriteInt32(result + PanelWidthOffset, facts.PanelWidth, Function);
        writer.WriteInt32(result + PanelHeightOffset, facts.PanelHeight, Function);
        writer.WriteText(result + PanelDisplayOffset, facts.Display, Function);
        return 0;
    }

    private static int WriteDisk(MachineFacts facts, AppWriter writer, int result)
    {
        const string Function = "system.disk";

        writer.WriteText(result + DiskNameOffset, facts.Disk, Function);
        writer.WriteInt32(result + DiskMegabytesOffset, facts.DiskMegabytes, Function);
        return 0;
    }

    private static int WriteNetwork(INetwork network, AppWriter writer, int result)
    {
        const string Function = "system.network";

        // Before the network is asked anything: an app whose record has no room gets nothing.
        writer.Require(result, NetworkSize, Function);

        NetworkConfiguration configuration = network.ReadConfiguration();
        writer.WriteText(result + NetworkDeviceOffset, configuration.Device, Function);
        writer.WriteText(result + NetworkMacAddressOffset, configuration.MacAddress, Function);
        writer.WriteText(result + NetworkAddressOffset, configuration.Address, Function);
        writer.WriteText(result + NetworkSubnetMaskOffset, configuration.SubnetMask, Function);
        writer.WriteText(result + NetworkGatewayOffset, configuration.Gateway, Function);
        writer.WriteText(result + NetworkDnsServerOffset, configuration.DnsServer, Function);
        return 0;
    }

    private static int WriteBattery(AppWriter writer, int result)
    {
        const string Function = "system.battery";

        writer.Require(result, BatterySize, Function);
        BatteryStatus? battery = Battery.Status;
        writer.WriteBoolean(result + BatteryPresentOffset, battery is not null, Function);
        writer.WriteInt32(result + BatteryPercentOffset, battery?.Percent ?? 0, Function);
        writer.WriteByte(result + BatteryChargeOffset, (byte)(battery?.Charge ?? ChargeState.OffCharger), Function);
        writer.WriteInt32(result + BatteryMillivoltsOffset, battery?.Reading.Millivolts ?? 0, Function);
        writer.WriteInt32(result + BatteryMilliamperesOffset, battery?.Milliamperes ?? 0, Function);
        return 0;
    }

    private static int WriteLink(LinkStatus link, AppWriter writer, int result)
    {
        const string Function = "system.link";

        writer.Require(result, LinkSize, Function);
        writer.WriteByte(result + LinkStateOffset, (byte)link.State, Function);
        writer.WriteText(result + LinkNameOffset, link.Network, Function);
        writer.WriteText(result + LinkProblemOffset, link.Problem, Function);
        return 0;
    }

    private static int WriteTime(DateTime now, AppWriter writer, int result)
    {
        const string Function = "system.time";

        writer.Require(result, TimeFields * sizeof(int), Function);
        int[] fields = [now.Year, now.Month, now.Day, now.Hour, now.Minute, now.Second, (int)now.DayOfWeek];
        for (int i = 0; i < fields.Length; i++)
        {
            writer.WriteInt32(result + (i * sizeof(int)), fields[i], Function);
        }

        return 0;
    }

    private static int WriteText(AppWriter writer, int result, string text, string function)
    {
        writer.WriteText(result, text, function);
        return 0;
    }
}
