// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using GlieseOS.Apps.Abi;
using GlieseOS.Drivers.Bluetooth.Link;
using GlieseOS.Wasm;

namespace GlieseOS.Apps.Interfaces;

/// <summary>
/// The "bluetooth" interface: the phone paired with the device (<see cref="PhoneLink"/>). The
/// device does what is asked on its own time: a function answers at once, and the app looks at
/// the status for what came of it. The code of a pairing is the system's to show, and no
/// function gives it.
/// </summary>
internal static class BluetoothInterface
{
    public const string Name = "bluetooth";

    // The status as the world's record lays it in the app's memory: state, name and problem (an
    // address and a length each), known.
    private const int StatusSize = 24;
    private const int StatusStateOffset = 0;
    private const int StatusNameOffset = 4;
    private const int StatusProblemOffset = 12;
    private const int StatusKnownOffset = 20;

    /// <param name="writer">Writes what a function returns into the app's memory.</param>
    public static WasmImports Create(AppWriter writer)
    {
        WasmImports imports = new(AppAbi.Interface(Name));

        // status(result): the record is written at "result".
        imports.AddAction("status", 1, (memory, arguments) => WriteStatus(writer, arguments[0]));
        imports.AddAction("turn", 1, (memory, arguments) =>
        {
            PhoneLink.Current?.Turn(arguments[0] != 0);
            return 0;
        });
        imports.AddAction("forget", 0, (memory, arguments) =>
        {
            PhoneLink.Current?.Forget();
            return 0;
        });
        return imports;
    }

    private static int WriteStatus(AppWriter writer, int result)
    {
        const string Function = "bluetooth.status";

        writer.Require(result, StatusSize, Function);
        PhoneLink? link = PhoneLink.Current;
        writer.WriteByte(result + StatusStateOffset, (byte)(link?.State ?? PhoneLinkState.Absent), Function);
        writer.WriteText(result + StatusNameOffset, link?.Name ?? string.Empty, Function);
        writer.WriteText(result + StatusProblemOffset, link?.Failure ?? string.Empty, Function);
        writer.WriteBoolean(result + StatusKnownOffset, link?.HasPhone ?? false, Function);
        return 0;
    }
}
