// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System.Collections.Generic;
using GlieseOS.Apps.Abi;
using GlieseOS.Drivers.Wifi;
using GlieseOS.Network;
using GlieseOS.Wasm;

namespace GlieseOS.Apps.Interfaces;

/// <summary>
/// The "wifi" interface: the WiFi networks around, and the one the device is on. The device does
/// what is asked on its own time (<see cref="WifiNetworks"/>): a function answers at once, and
/// the app looks at the status for what came of it. No function gives a password back.
/// </summary>
internal static class WifiInterface
{
    public const string Name = "wifi";

    // The status as the world's record lays it in the app's memory: state, network, name (an
    // address and a length), problem, looking, looks.
    private const int StatusSize = 24;
    private const int StatusStateOffset = 0;
    private const int StatusNetworkOffset = 4;
    private const int StatusNameOffset = 8;
    private const int StatusProblemOffset = 16;
    private const int StatusLookingOffset = 17;
    private const int StatusLooksOffset = 20;

    // A network: id, name, signal, access, known.
    private const int NetworkSize = 20;
    private const int NetworkAlignment = 4;
    private const int NetworkIdOffset = 0;
    private const int NetworkNameOffset = 4;
    private const int NetworkSignalOffset = 12;
    private const int NetworkAccessOffset = 16;
    private const int NetworkKnownOffset = 17;

    /// <param name="writer">Writes what a function returns into the app's memory.</param>
    public static WasmImports Create(AppWriter writer)
    {
        WasmImports imports = new(AppAbi.Interface(Name));

        // status(result) and networks(result): what they return is written at "result".
        imports.AddAction("status", 1, (memory, arguments) => WriteStatus(writer, arguments[0]));
        imports.AddAction("networks", 1, (memory, arguments) => WriteNetworks(writer, arguments[0]));
        imports.AddAction("look", 0, (memory, arguments) =>
        {
            WifiRadio.Look();
            return 0;
        });

        // join(network, password, length): 1 when the device goes about it.
        imports.AddFunction("join", 3, (memory, arguments) => WifiNetworks.Join(arguments[0], AppReader.Read(memory, arguments[1], arguments[2], "wifi.join")) ? 1 : 0);
        imports.AddAction("leave", 0, (memory, arguments) =>
        {
            WifiNetworks.Leave();
            return 0;
        });
        imports.AddAction("forget", 1, (memory, arguments) =>
        {
            WifiNetworks.Forget(arguments[0]);
            return 0;
        });
        return imports;
    }

    private static int WriteStatus(AppWriter writer, int result)
    {
        const string Function = "wifi.status";

        writer.Require(result, StatusSize, Function);
        WifiReport report = WifiNetworks.Report;
        writer.WriteByte(result + StatusStateOffset, (byte)report.State, Function);
        writer.WriteInt32(result + StatusNetworkOffset, WifiNetworks.IdOf(report), Function);
        writer.WriteText(result + StatusNameOffset, report.Network is null ? string.Empty : WifiNetwork.Readable(report.Network.Name), Function);
        writer.WriteByte(result + StatusProblemOffset, (byte)report.Problem, Function);
        writer.WriteBoolean(result + StatusLookingOffset, report.IsLooking, Function);
        writer.WriteInt32(result + StatusLooksOffset, report.Looks, Function);
        return 0;
    }

    private static int WriteNetworks(AppWriter writer, int result)
    {
        const string Function = "wifi.networks";

        writer.Require(result, 2 * sizeof(int), Function);
        List<WifiChoice> networks = WifiNetworks.Around;
        int list = writer.Allocate(NetworkAlignment, networks.Count * NetworkSize, Function);
        for (int i = 0; i < networks.Count; i++)
        {
            WifiChoice network = networks[i];
            int record = list + (i * NetworkSize);
            writer.WriteInt32(record + NetworkIdOffset, network.Id, Function);
            writer.WriteText(record + NetworkNameOffset, WifiNetwork.Readable(network.NameBytes), Function);
            writer.WriteInt32(record + NetworkSignalOffset, network.Signal, Function);
            writer.WriteByte(record + NetworkAccessOffset, (byte)network.Access, Function);
            writer.WriteBoolean(record + NetworkKnownOffset, network.IsKnown, Function);
        }

        writer.WriteList(result, list, networks.Count, Function);
        return 0;
    }
}
