// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;

namespace PegasiOS.Sdk;

/// <summary>
/// The phone's storage, the folders and the files of its volume: the "storage" interface. An
/// app has it when its package.xml asks, with &lt;Uses interface="storage" /&gt;; without it,
/// the app is not loaded.
/// <para>
/// A path names a place of the volume from its root, "/", with one "/" before each name
/// ("/Documents/Notes"). What goes wrong on a volume is the answer of a request, a
/// <see cref="FileResult" />, and no exception: a folder that is gone, a name that is taken,
/// a text that is no path.
/// </para>
/// </summary>
public static class Storage
{
    /// <summary>The path of the volume's root.</summary>
    public const string Root = "/";

    /// <summary>What the storage is ready for now. The other members need <see cref="StorageState.Ready" />.</summary>
    public static StorageState State => StorageImports.State();

    /// <summary>
    /// Lays a volume on a blank disk, with the phone's folders in it. A disk in any other state
    /// is left as it is, and the answer is <see cref="FileResult.NotReady" />.
    /// </summary>
    public static FileResult SetUp()
    {
        return StorageImports.SetUp();
    }

    /// <summary>
    /// A part of what a folder holds: of the folder listed in that order, the entries from
    /// the place <paramref name="first" />, from 0, and <paramref name="count" /> of them at
    /// most. The listing says how many the folder holds in all. An app reads a long folder a
    /// part at a time: the system gives 1024 entries at most in one answer, and taking an
    /// entry in costs an app's code far more than listing it costs the system. The listing's
    /// result is <see cref="FileResult.NotFound" /> for a path no folder has.
    /// </summary>
    public static FolderListing ReadFolder(string path, FolderOrder order, int first, int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(first);
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        return StorageImports.ReadFolder(path, order, (uint)first, (uint)count);
    }

    /// <summary>
    /// Makes an empty folder. The folder it goes in must be there. The answer is
    /// <see cref="FileResult.BadPath" /> for a name the phone's volume does not keep as it is
    /// written: one with any of " * : &lt; &gt; ? | in it, with a space at either end or with a
    /// dot at the end.
    /// </summary>
    public static FileResult CreateFolder(string path)
    {
        return StorageImports.CreateFolder(path);
    }

    /// <summary>
    /// Deletes a file, or a folder with all it holds. When the answer is
    /// <see cref="FileResult.Failed" />, a part of what the folder held may be gone.
    /// </summary>
    public static FileResult Delete(string path)
    {
        return StorageImports.Delete(path);
    }

    /// <summary>
    /// Gives a file or a folder another name, in the folder it is in: the name is one name,
    /// with no "/" in it. The answer is <see cref="FileResult.AlreadyExists" /> when something
    /// else in the folder has that name, and <see cref="FileResult.BadPath" /> for a name the
    /// volume does not keep as it is written, as for <see cref="CreateFolder" />.
    /// </summary>
    public static FileResult Rename(string path, string name)
    {
        return StorageImports.Rename(path, name);
    }

    /// <summary>
    /// What a text file holds, 64 KiB at most. The answer's result is
    /// <see cref="FileResult.TooLarge" /> for a larger file, and <see cref="FileResult.NotText" />
    /// for one whose bytes are not UTF-8, or hold a zero. The byte order mark a file may start
    /// with is not part of the text. The text goes into the app's memory, which costs the app
    /// some 7.5 million instructions for 64 KiB: <see cref="LoadText" /> puts it in a TextArea
    /// for nothing.
    /// </summary>
    public static TextFile ReadText(string path)
    {
        return StorageImports.ReadText(path);
    }

    /// <summary>
    /// Writes a text to a file, in UTF-8, 64 KiB at most. The folder it goes in must be there.
    /// With <paramref name="replace" />, the text takes the place of the file that has the
    /// path; without it, the answer is <see cref="FileResult.AlreadyExists" /> when something
    /// has the path. The answer is <see cref="FileResult.BadPath" /> for a name the volume does
    /// not keep as it is written, as for <see cref="CreateFolder" />.
    /// </summary>
    public static FileResult WriteText(string path, string text, bool replace)
    {
        return StorageImports.WriteText(path, text, replace);
    }

    /// <summary>
    /// Puts what a text file holds in a TextArea of the layout, as <see cref="ReadText" /> reads
    /// it, without the text passing through the app's memory. The TextArea keeps the ends of the
    /// file's lines: a file whose lines end with a carriage return and a line feed shows line
    /// feeds alone, and <see cref="SaveText" /> writes them back as they were. The TextArea is as
    /// it was when the answer is not <see cref="FileResult.Done" />. An element that is no
    /// TextArea stops the app.
    /// </summary>
    public static FileResult LoadText(string path, Element area)
    {
        return StorageImports.LoadText(path, area.Number);
    }

    /// <summary>
    /// Writes what a TextArea of the layout holds to a file, as <see cref="WriteText" /> writes a
    /// text, without the text passing through the app's memory: with the ends of lines of the
    /// file <see cref="LoadText" /> put in it, and line feeds after <see cref="Element.SetText" />.
    /// An element that is no TextArea stops the app.
    /// </summary>
    public static FileResult SaveText(string path, Element area, bool replace)
    {
        return StorageImports.SaveText(path, area.Number, replace);
    }

    /// <summary>
    /// Has the system show the app that opens a file, with that file, once the action that
    /// asked returns: the app of the first package whose package.xml names the ending of the
    /// file's name (&lt;Opens ending="txt" /&gt;), the ones the phone comes with first. The
    /// answer is <see cref="FileResult.NoApp" /> when no app opens it, or it is a folder.
    /// </summary>
    public static FileResult Open(string path)
    {
        return StorageImports.Open(path);
    }
}
