// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Unicode;
using Aura.UI.Screens;
using GlieseOS.Apps.Abi;
using GlieseOS.Network;
using GlieseOS.Packages;
using GlieseOS.Storage;
using GlieseOS.Wasm;

namespace GlieseOS.Apps.Interfaces;

/// <summary>
/// The "storage" interface: the folders and the files of the device's volume, and setting up a
/// disk that has none. An app names a place by a path from the volume's root, which is checked
/// here (<see cref="FilePath.IsValid"/>): a text that is no such path is answered
/// <see cref="FileResult.BadPath"/>, and the store never sees it.
/// <para>
/// A folder is listed a part at a time, in an order the system sorts it in: an app's code is
/// slow next to the kernel's, and a folder can hold more than an app has the time to take in
/// one call.
/// </para>
/// <para>
/// A text file is read and written as a text, not as bytes: the kernel checks that a file is
/// UTF-8 before an app has its text. The text goes into the app's memory (read-text,
/// write-text), or straight into a TextArea of its layout and back (load-text, save-text):
/// 64 KiB of text are some 7.5 million of the app's instructions each way, and nothing when
/// the app never holds the text.
/// </para>
/// <para>
/// What goes wrong on a volume (a folder that is gone, a name that is taken) is the answer of
/// a request, not a mistake of the app: the app goes on. A text outside the app's memory
/// stops it, as for any interface, and so does an element that is no TextArea.
/// </para>
/// <para>
/// One file is no app's: the one of the WiFi networks the device knows, which holds their keys
/// (<see cref="WifiBook"/>). It is listed, and any request on it is answered
/// <see cref="FileResult.Failed"/>, as is one that would move its folder.
/// </para>
/// </summary>
internal static class StorageInterface
{
    public const string Name = "storage";

    /// <summary>The most entries of a folder an app is given at a time.</summary>
    public const int MaxEntries = 1024;

    /// <summary>The largest text an app reads from a file or writes to one, in bytes of UTF-8: 64 KiB.</summary>
    public const int MaxTextBytes = 64 * 1024;

    /// <summary>The file of the WiFi networks' keys.</summary>
    private static readonly ReservedFile s_keys = new(WifiBook.FilePath);

    /// <summary>How many cases "folder-order" has.</summary>
    private const int FolderOrders = 2;

    // A text file as the world's record lays it: result, then the text (an address and a length).
    private const int TextFileSize = 12;
    private const int TextFileResultOffset = 0;
    private const int TextFileTextOffset = 4;

    // An entry as the world's record lays it in the app's memory: name (an address and a
    // length), folder, size. The size is 64 bits, which the record is aligned on.
    private const int EntrySize = 24;
    private const int EntryAlignment = 8;
    private const int EntryNameOffset = 0;
    private const int EntryFolderOffset = 8;
    private const int EntrySizeOffset = 16;

    // A listing: result, entries (an address and a count), total.
    private const int ListingSize = 16;
    private const int ListingResultOffset = 0;
    private const int ListingEntriesOffset = 4;
    private const int ListingTotalOffset = 12;

    /// <param name="store">The device's storage.</param>
    /// <param name="packages">The device's packages, for the app that opens a file.</param>
    /// <param name="writer">Writes what a function returns into the app's memory.</param>
    /// <param name="element">
    /// The element the app has that number for, from the function the app called: it throws a
    /// <see cref="WasmException"/> for a number the app was never given.
    /// </param>
    public static WasmImports Create(IFileStore store, IPackageManager packages, AppWriter writer, Func<int, string, ScreenElement> element)
    {
        WasmImports imports = new(AppAbi.Interface(Name));

        // state(): what the storage is ready for, as the state's place in the enum.
        imports.AddFunction("state", 0, (memory, arguments) => (int)store.State);

        // set-up(): a volume on a blank disk. A result, as its place in the enum.
        imports.AddFunction("set-up", 0, (memory, arguments) => (int)store.SetUp());

        // read-folder(path, length, order, first, count, result): the listing is written at "result".
        imports.AddAction("read-folder", 6, (memory, arguments) => ReadFolder(
            store,
            writer,
            AppReader.Read(memory, arguments[0], arguments[1], "storage.read-folder"),
            new FolderPart(arguments[2], arguments[3], arguments[4]),
            arguments[5]));

        // create-folder(path, length) and delete(path, length): a result.
        imports.AddFunction("create-folder", 2, (memory, arguments) =>
            (int)CreateFolder(store, AppReader.Read(memory, arguments[0], arguments[1], "storage.create-folder")));
        imports.AddFunction("delete", 2, (memory, arguments) =>
            (int)Delete(store, AppReader.Read(memory, arguments[0], arguments[1], "storage.delete")));

        // rename(path, length, name, length): a result.
        imports.AddFunction("rename", 4, (memory, arguments) => (int)Rename(
            store,
            AppReader.Read(memory, arguments[0], arguments[1], "storage.rename"),
            AppReader.Read(memory, arguments[2], arguments[3], "storage.rename")));

        // read-text(path, length, result): the text file is written at "result".
        imports.AddAction("read-text", 3, (memory, arguments) => ReadText(
            store,
            writer,
            AppReader.Read(memory, arguments[0], arguments[1], "storage.read-text"),
            arguments[2]));

        // write-text(path, length, text, length, replace): a result.
        imports.AddFunction("write-text", 5, (memory, arguments) => (int)WriteText(store, memory, arguments));

        // load-text(path, length, element): a result. "element" is a TextArea.
        imports.AddFunction("load-text", 3, (memory, arguments) => (int)LoadText(
            store,
            AppReader.Read(memory, arguments[0], arguments[1], "storage.load-text"),
            TextArea(element, arguments[2], "storage.load-text")));

        // save-text(path, length, element, replace): a result.
        imports.AddFunction("save-text", 4, (memory, arguments) => (int)SaveText(
            store,
            AppReader.Read(memory, arguments[0], arguments[1], "storage.save-text"),
            TextArea(element, arguments[2], "storage.save-text"),
            arguments[3] != 0));

        // open(path, length): a result.
        imports.AddFunction("open", 2, (memory, arguments) =>
            (int)Open(store, packages, AppReader.Read(memory, arguments[0], arguments[1], "storage.open")));
        return imports;
    }

    /// <summary>read-text(path, length, result): what a text file holds, written in the app's memory.</summary>
    private static int ReadText(IFileStore store, AppWriter writer, string path, int result)
    {
        const string Function = "storage.read-text";

        writer.Require(result, TextFileSize, Function);
        FileResult outcome = ReadTextFile(store, path, out string text);

        // The text first: the app's allocator runs for it, and is code.
        writer.WriteText(result + TextFileTextOffset, text, Function);
        writer.WriteByte(result + TextFileResultOffset, (byte)outcome, Function);
        return 0;
    }

    /// <summary>Puts what a text file holds in a text area, as read-text reads it. The area is as it was when the file is not read.</summary>
    private static FileResult LoadText(IFileStore store, string path, ScreenElement area)
    {
        FileResult outcome = ReadTextFile(store, path, out string text);
        if (outcome == FileResult.Done)
        {
            area.FileText = text;
        }

        return outcome;
    }

    /// <summary>Writes what a text area holds to a file, as write-text writes a text, with the ends of lines the area's file had.</summary>
    private static FileResult SaveText(IFileStore store, string path, ScreenElement area, bool replace)
    {
        string text = area.FileText;
        FileResult allowed = CanWrite(store, path, Encoding.UTF8.GetByteCount(text), replace);
        return allowed == FileResult.Done ? store.WriteFile(path, Encoding.UTF8.GetBytes(text)) : allowed;
    }

    /// <summary>
    /// What a text file holds: the file is read whole, and is a text when its bytes are UTF-8
    /// with no zero among them. The byte order mark an editor may have put at its start is not
    /// part of the text.
    /// </summary>
    /// <param name="text">The text, empty unless the result is done.</param>
    private static FileResult ReadTextFile(IFileStore store, string path, out string text)
    {
        text = string.Empty;
        if (!FilePath.IsValid(path) || path == FilePath.Root)
        {
            return FileResult.BadPath;
        }

        if (s_keys.Is(path))
        {
            return FileResult.Failed;
        }

        FileResult outcome = store.ReadFile(path, MaxTextBytes, out byte[] bytes);
        if (outcome != FileResult.Done)
        {
            return outcome;
        }

        ReadOnlySpan<byte> content = bytes;
        if (content.StartsWith(Encoding.UTF8.Preamble))
        {
            content = content[Encoding.UTF8.Preamble.Length..];
        }

        if (!Utf8.IsValid(content) || content.Contains((byte)0))
        {
            return FileResult.NotText;
        }

        text = Encoding.UTF8.GetString(content);
        return FileResult.Done;
    }

    /// <summary>Whether a text of that length may be written at the path: done, or why not.</summary>
    /// <param name="length">The text's length, in bytes of UTF-8.</param>
    /// <param name="replace">Whether the text takes the place of a file that has the path.</param>
    private static FileResult CanWrite(IFileStore store, string path, int length, bool replace)
    {
        if (!FilePath.IsValid(path) || path == FilePath.Root)
        {
            return FileResult.BadPath;
        }

        if (s_keys.Is(path))
        {
            return FileResult.Failed;
        }

        if (length > MaxTextBytes)
        {
            return FileResult.TooLarge;
        }

        return !replace && store.TryStat(path, out _) ? FileResult.AlreadyExists : FileResult.Done;
    }

    /// <summary>The element the app has that number for, which must be a TextArea.</summary>
    /// <exception cref="WasmException">The app has no element of that number, or it is no TextArea.</exception>
    private static ScreenElement TextArea(Func<int, string, ScreenElement> element, int number, string function)
    {
        ScreenElement area = element(number, function);
        if (area.Kind != "TextArea")
        {
            throw new WasmException($"{function}: the {area.Kind} '{area.Id}' is no TextArea.");
        }

        return area;
    }

    /// <summary>
    /// write-text(path, length, text, length, replace): writes a text to a file, in UTF-8, in
    /// place of the file that has the path when the app says so. A text too large for a file
    /// is an answer, told before a byte of it is read.
    /// </summary>
    private static FileResult WriteText(IFileStore store, ReadOnlySpan<byte> memory, ReadOnlySpan<int> arguments)
    {
        const string Function = "storage.write-text";

        string path = AppReader.Read(memory, arguments[0], arguments[1], Function);
        AppReader.Check(memory, arguments[2], arguments[3], Function);
        FileResult allowed = CanWrite(store, path, arguments[3], arguments[4] != 0);
        if (allowed != FileResult.Done)
        {
            return allowed;
        }

        string text = AppReader.Read(memory, arguments[2], arguments[3], Function, MaxTextBytes);
        return store.WriteFile(path, Encoding.UTF8.GetBytes(text));
    }

    /// <summary>Has the app that opens a file shown with it, once the app that asked has returned.</summary>
    private static FileResult Open(IFileStore store, IPackageManager packages, string path)
    {
        if (!FilePath.IsValid(path) || path == FilePath.Root)
        {
            return FileResult.BadPath;
        }

        if (store.State != StorageState.Ready)
        {
            return FileResult.NotReady;
        }

        if (!store.TryStat(path, out FileEntry? entry))
        {
            return FileResult.NotFound;
        }

        // A folder is no file an app opens.
        return !entry.IsFolder && packages.OpenFile(path) ? FileResult.Done : FileResult.NoApp;
    }

    private static int ReadFolder(IFileStore store, AppWriter writer, string path, FolderPart part, int result)
    {
        const string Function = "storage.read-folder";

        writer.Require(result, ListingSize, Function);
        if (part.Order < 0 || part.Order >= FolderOrders)
        {
            throw new WasmException($"{Function}: the order {part.Order}, and the system has {FolderOrders}.");
        }

        // The folder is read whole and sorted before a byte is written: the app's allocator
        // runs between two entries, and is code.
        List<FileEntry> entries = [];
        FileResult outcome = FilePath.IsValid(path) ? store.ReadFolder(path, entries) : FileResult.BadPath;
        if (outcome != FileResult.Done)
        {
            entries.Clear();
        }

        entries.Sort((FolderOrder)part.Order == FolderOrder.Size ? CompareBySize : CompareByName);

        // The part asked for, as far as the folder goes. Both numbers are unsigned in the world.
        int first = part.First < 0 ? entries.Count : Math.Min(part.First, entries.Count);
        int wanted = part.Count < 0 ? MaxEntries : Math.Min(part.Count, MaxEntries);
        int count = Math.Min(wanted, entries.Count - first);

        int list = writer.Allocate(EntryAlignment, count * EntrySize, Function);
        for (int i = 0; i < count; i++)
        {
            FileEntry entry = entries[first + i];
            int record = list + (i * EntrySize);
            writer.WriteText(record + EntryNameOffset, entry.Name, Function);
            writer.WriteBoolean(record + EntryFolderOffset, entry.IsFolder, Function);
            writer.WriteInt64(record + EntrySizeOffset, (long)entry.Size, Function);
        }

        writer.WriteByte(result + ListingResultOffset, (byte)outcome, Function);
        writer.WriteList(result + ListingEntriesOffset, list, count, Function);
        writer.WriteInt32(result + ListingTotalOffset, entries.Count, Function);
        return 0;
    }

    /// <summary>Folders before files, then by name without regard to case.</summary>
    private static int CompareByName(FileEntry left, FileEntry right)
    {
        if (left.IsFolder != right.IsFolder)
        {
            return left.IsFolder ? -1 : 1;
        }

        // Two names a volume tells apart by their case alone keep one order.
        int order = string.Compare(left.Name, right.Name, StringComparison.OrdinalIgnoreCase);
        return order != 0 ? order : string.CompareOrdinal(left.Name, right.Name);
    }

    /// <summary>Folders before files, the largest files first, then by name.</summary>
    private static int CompareBySize(FileEntry left, FileEntry right)
    {
        if (left.IsFolder == right.IsFolder && left.Size != right.Size)
        {
            return left.Size > right.Size ? -1 : 1;
        }

        return CompareByName(left, right);
    }

    private static FileResult CreateFolder(IFileStore store, string path)
    {
        return !FilePath.IsValid(path) ? FileResult.BadPath : s_keys.Is(path) ? FileResult.Failed : store.CreateFolder(path);
    }

    private static FileResult Delete(IFileStore store, string path)
    {
        // The root is a path, and not one to delete.
        return !FilePath.IsValid(path) || path == FilePath.Root ? FileResult.BadPath : s_keys.Is(path) ? FileResult.Failed : store.Delete(path);
    }

    private static FileResult Rename(IFileStore store, string path, string name)
    {
        // The root has no name to change, and a name is one name: no path.
        bool valid = FilePath.IsValid(path) && path != FilePath.Root && FilePath.IsName(name);
        return !valid ? FileResult.BadPath : s_keys.IsMovedBy(path, name) ? FileResult.Failed : store.Rename(path, name);
    }
}
