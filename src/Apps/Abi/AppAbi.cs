// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

namespace GlieseOS.Apps.Abi;

/// <summary>
/// The names an app's module and the kernel know each other by. An app is built by NetWasm
/// from the world in apps/sdk/wit/pegasi.wit, as a plain core module: these are the names
/// that toolchain gives the world's parts ("cm32p2", the component model's ABI for a module
/// with 32-bit addresses). Values cross as the canonical ABI lays them: a text is an address
/// and a length in bytes, in UTF-8; a list is an address and a count.
/// </summary>
internal static class AppAbi
{
    /// <summary>The memory the module defines and exports.</summary>
    public const string Memory = "cm32p2_memory";

    /// <summary>Sets the module's runtime up. Called once, before any other of its functions.</summary>
    public const string Initialize = "cm32p2_initialize";

    /// <summary>
    /// The module's allocator: (old address, old size, alignment, new size), which answers an
    /// address. The kernel has the module allocate the room for what it returns to it.
    /// </summary>
    public const string Allocate = "cm32p2_realloc";

    /// <summary>What comes before the name of one of the world's functions in the name the module exports it under.</summary>
    public const string ExportPrefix = "cm32p2||";

    /// <summary>The world's "start": called once, when the app is loaded.</summary>
    public const string Start = ExportPrefix + "start";

    /// <summary>The world's "run": runs the action of the app that has that number.</summary>
    public const string Run = ExportPrefix + "run";

    /// <summary>
    /// What follows an export's name in the name of its post-return function, which the ABI has
    /// the caller call once it has read what the export returned.
    /// </summary>
    public const string PostReturnSuffix = "_post";

    // A row of a list as the world's "list-row" lays it in the app's memory: its picture, as
    // the place of its case in "row-icon", then three texts (its title, its note, its detail),
    // each an address and a length.
    public const int ListRowIconOffset = 0;
    public const int ListRowTextsOffset = 4;
    public const int ListRowTexts = 3;
    public const int ListRowSize = ListRowTextsOffset + (ListRowTexts * 2 * sizeof(int));

    /// <summary>How many cases "row-icon" has.</summary>
    public const int RowIcons = 15;

    // A row of a card as the world's "card-row" lays it: two texts (its title, its value), then
    // its switch, as the place of its case in "row-switch".
    public const int CardRowTexts = 2;
    public const int CardRowSwitchOffset = CardRowTexts * 2 * sizeof(int);
    public const int CardRowSize = CardRowSwitchOffset + sizeof(int);

    /// <summary>The module name an app imports the functions of an interface of the world from.</summary>
    /// <param name="name">The interface's name, as the world and a manifest give it ("processes").</param>
    public static string Interface(string name)
    {
        return $"cm32p2|pegasi:os/{name}@0.1";
    }
}
