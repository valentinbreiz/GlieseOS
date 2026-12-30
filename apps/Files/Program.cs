// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;
using System.Collections.Generic;
using PegasiOS.Sdk;

namespace Files;

/// <summary>
/// Files: the folders and the files of the phone's storage. The screen is Files.xml: where
/// the folder shown is, a list of what it holds, and a bar of commands. This class fills it
/// and answers its events.
/// <para>
/// A tap on a row opens a folder, or tells of a file. Back goes to the folder above, and
/// leaves the app from the top one. A finger that stays on a row, or Select, starts a
/// selection: each row then has a box, and the bar deletes or renames what is marked. On a
/// disk with no volume the bar has Set up, which makes one.
/// </para>
/// <para>
/// A folder is read a part at a time, the next part when the list nears its last row: a
/// folder can hold more than one call has the time to take in. The system sorts it.
/// </para>
/// <para>
/// Nothing is deleted, and no disk is set up, before a dialog says what will be and is
/// answered.
/// </para>
/// </summary>
internal static class Program
{
    /// <summary>How many entries of a folder are read, and given a row, at a time: some screens of the list.</summary>
    private const int PageEntries = 48;

    /// <summary>
    /// The most entries read again in one call after something in the folder changed. The
    /// list stays where it was scrolled to as far as that.
    /// </summary>
    private const int MaxReloaded = 192;

    /// <summary>The most entries All has a folder read up to, to mark them.</summary>
    private const int MaxSelected = 480;

    /// <summary>How many characters of the phone's font a label has room for across the screen.</summary>
    private const int PathColumns = 42;

    /// <summary>What the top folder of the storage is called.</summary>
    private const string RootName = "Phone";

    /// <summary>What stands between two folders of the place shown: "Phone > Documents".</summary>
    private const string CrumbSeparator = " > ";

    private const string EmptyFolderText = "This folder is empty.";
    private const string NoDiskText = "The phone has no disk.";
    private const string BlankDiskText = "This disk has no volume yet.\nSet up makes one, with the phone's folders in it.";
    private const string UnreadableDiskText = "The disk holds something the phone does not read.\nIt is left as it is.";
    private const string SelectText = "Tap what to select";
    private const string NoNameText = "Type a name.";
    private const string NameTakenText = "Something in this folder has that name already.";
    private const string BadNameText = "A name cannot hold any of / \\ \" * : < > ? | and cannot end with a dot.";
    private const string ByNameText = "By name";
    private const string BySizeText = "By size";
    private const string AllText = "All";
    private const string NoneText = "None";

    /// <summary>The entries of the folder shown that were read, in the order they are listed: each has a row.</summary>
    private static readonly List<Entry> s_entries = [];

    /// <summary>The names the delete dialog asked about.</summary>
    private static readonly List<string> s_targets = [];

    // The elements of the layout.
    private static Element s_pathLabel;
    private static Element s_list;
    private static Element s_folderBar;
    private static Element s_selectionBar;
    private static Element s_setUpBar;
    private static Element s_select;
    private static Element s_sort;
    private static Element s_delete;
    private static Element s_rename;
    private static Element s_selectAll;
    private static Element s_newFolderDialog;
    private static Element s_newFolderName;
    private static Element s_renameDialog;
    private static Element s_renameName;
    private static Element s_deleteDialog;
    private static Element s_setUpDialog;
    private static Element s_detailsDialog;
    private static Element s_noticeDialog;

    private static StorageState s_state;

    /// <summary>The path of the folder shown.</summary>
    private static string s_path = Storage.Root;

    /// <summary>How many entries the folder shown holds in all.</summary>
    private static int s_total;

    private static FolderOrder s_order;

    /// <summary>The list is marking: a tap marks a row where it would open it.</summary>
    private static bool s_selecting;

    /// <summary>The name of the entry the rename dialog asked about.</summary>
    private static string s_renamed = string.Empty;

    /// <summary>What the system calls once, when the app is loaded.</summary>
    public static void Start()
    {
        s_pathLabel = App.Find("path");
        s_list = App.Find("entries");
        s_folderBar = App.Find("folder-bar");
        s_selectionBar = App.Find("selection-bar");
        s_setUpBar = App.Find("set-up-bar");
        s_select = App.Find("select");
        s_sort = App.Find("sort");
        s_delete = App.Find("delete");
        s_rename = App.Find("rename");
        s_selectAll = App.Find("select-all");
        s_newFolderDialog = App.Find("new-folder-dialog");
        s_newFolderName = App.Find("new-folder-name");
        s_renameDialog = App.Find("rename-dialog");
        s_renameName = App.Find("rename-name");
        s_deleteDialog = App.Find("delete-dialog");
        s_setUpDialog = App.Find("set-up-dialog");
        s_detailsDialog = App.Find("details-dialog");
        s_noticeDialog = App.Find("notice-dialog");

        App.On("open", OnOpen);
        App.On("hold", OnHold);
        App.On("mark", ShowSelection);
        App.On("more", OnMore);
        App.On("back", OnBack);
        App.On("new-folder", OnNewFolder);
        App.On("create", OnCreate);
        App.On("select", OnSelect);
        App.On("sort", OnSort);
        App.On("delete", OnDelete);
        App.On("delete-marked", OnDeleteMarked);
        App.On("rename", OnRename);
        App.On("rename-to", OnRenameTo);
        App.On("select-all", OnSelectAll);
        App.On("cancel", StopSelecting);
        App.On("set-up", OnSetUp);
        App.On("set-up-disk", OnSetUpDisk);

        ShowStorage();
    }

    /// <summary>
    /// A tap on a row: it opens a folder, or has the system open a file in the app that opens
    /// its kind, and tells of a file no app opens.
    /// </summary>
    private static void OnOpen()
    {
        int index = TakeTappedRow();
        if (index < 0)
        {
            return;
        }

        Entry entry = s_entries[index];
        if (entry.IsFolder)
        {
            Open(Join(s_path, entry.Name));
            return;
        }

        string path = Join(s_path, entry.Name);
        FileResult opened = Storage.Open(path);
        App.Log($"open {path}: {Outcome(opened)}");
        if (opened == FileResult.Done)
        {
            return;
        }

        if (opened == FileResult.NotFound)
        {
            // Gone since the folder was read.
            Reload();
            return;
        }

        string size = entry.Size >= 1024 ? $"{entry.Detail} ({entry.Size} bytes)" : entry.Detail;
        s_detailsDialog.SetText($"{entry.Name}\n{entry.Kind}, {size}\nIn {Crumbs(s_path)}");
        s_detailsDialog.Show();
    }

    /// <summary>A finger stayed on a row: a selection starts, with that row in it.</summary>
    private static void OnHold()
    {
        int index = TakeTappedRow();
        if (index < 0)
        {
            return;
        }

        StartSelecting();
        s_list.SetMark(index, true);
        ShowSelection();
    }

    /// <summary>The list is near its last row: the entries that follow, when the folder holds more.</summary>
    private static void OnMore()
    {
        if (s_state == StorageState.Ready && s_entries.Count < s_total)
        {
            Read(s_entries.Count, PageEntries);
        }
    }

    /// <summary>
    /// Back: out of a selection, then to the folder above, with the folder that was left in
    /// sight. From the top folder, and on a storage that shows none, it leaves the app.
    /// </summary>
    private static void OnBack()
    {
        if (s_selecting)
        {
            StopSelecting();
            return;
        }

        if (s_state != StorageState.Ready || s_path == Storage.Root)
        {
            App.Leave();
            return;
        }

        string left = s_path.Substring(s_path.LastIndexOf('/') + 1);
        Open(Parent(s_path));
        ShowEntry(left);
    }

    private static void OnNewFolder()
    {
        s_newFolderDialog.SetText(string.Empty);
        s_newFolderName.SetText(string.Empty);
        s_newFolderDialog.Show();
    }

    /// <summary>The new folder's name was typed. A name the folder cannot take is asked for again.</summary>
    private static void OnCreate()
    {
        string name = s_newFolderName.GetText().Trim();
        string? problem = ProblemOf(name);
        if (problem is not null)
        {
            AskAgain(s_newFolderDialog, problem);
            return;
        }

        string path = Join(s_path, name);
        FileResult result = Storage.CreateFolder(path);
        App.Log($"create {path}: {Outcome(result)}");
        switch (result)
        {
            case FileResult.Done:
                Reload();
                ShowEntry(name);
                break;
            case FileResult.AlreadyExists:
                AskAgain(s_newFolderDialog, NameTakenText);
                break;
            case FileResult.BadPath:
                AskAgain(s_newFolderDialog, BadNameText);
                break;
            default:
                Reload();
                Notice($"The folder was not made: {Reason(result)}.");
                break;
        }
    }

    private static void OnSelect()
    {
        if (s_entries.Count > 0)
        {
            StartSelecting();
        }
    }

    /// <summary>The other order, which the command then names: the folder is listed again from its top.</summary>
    private static void OnSort()
    {
        s_order = s_order == FolderOrder.Name ? FolderOrder.Size : FolderOrder.Name;
        s_sort.SetText(s_order == FolderOrder.Name ? ByNameText : BySizeText);
        Open(s_path);
    }

    /// <summary>Says what would be deleted, and waits for the dialog's answer.</summary>
    private static void OnDelete()
    {
        s_targets.Clear();
        bool folders = false;
        foreach (int index in s_list.GetMarks())
        {
            if (index < s_entries.Count)
            {
                s_targets.Add(s_entries[index].Name);
                folders |= s_entries[index].IsFolder;
            }
        }

        if (s_targets.Count == 0)
        {
            return;
        }

        string what;
        if (s_targets.Count > 1)
        {
            what = folders ? $"{s_targets.Count} items will be deleted, folders with all they hold." : $"{s_targets.Count} items will be deleted.";
        }
        else
        {
            what = folders ? $"\"{s_targets[0]}\" will be deleted with all it holds." : $"\"{s_targets[0]}\" will be deleted.";
        }

        s_deleteDialog.SetText($"{what} This cannot be undone.");
        s_deleteDialog.Show();
    }

    private static void OnDeleteMarked()
    {
        int kept = 0;
        foreach (string name in s_targets)
        {
            string path = Join(s_path, name);
            FileResult result = Storage.Delete(path);
            App.Log($"delete {path}: {Outcome(result)}");

            // What was gone already is as good as deleted.
            if (result != FileResult.Done && result != FileResult.NotFound)
            {
                kept++;
            }
        }

        s_targets.Clear();
        StopSelecting();
        Reload();
        if (kept > 0)
        {
            Notice($"{TextFormats.Count(kept, "item")} could not be deleted: the disk refused.");
        }
    }

    /// <summary>Asks for the new name of the one entry that is marked.</summary>
    private static void OnRename()
    {
        int[] marks = s_list.GetMarks();
        if (marks.Length != 1 || marks[0] >= s_entries.Count)
        {
            return;
        }

        s_renamed = s_entries[marks[0]].Name;
        s_renameDialog.SetText(string.Empty);
        s_renameName.SetText(s_renamed);
        s_renameDialog.Show();
    }

    /// <summary>The new name was typed. A name the folder cannot take is asked for again.</summary>
    private static void OnRenameTo()
    {
        string name = s_renameName.GetText().Trim();
        string? problem = ProblemOf(name);
        if (problem is not null)
        {
            AskAgain(s_renameDialog, problem);
            return;
        }

        if (name == s_renamed)
        {
            StopSelecting();
            return;
        }

        string path = Join(s_path, s_renamed);
        FileResult result = Storage.Rename(path, name);
        App.Log($"rename {path} to {name}: {Outcome(result)}");
        switch (result)
        {
            case FileResult.Done:
                StopSelecting();
                Reload();
                ShowEntry(name);
                break;
            case FileResult.AlreadyExists:
                AskAgain(s_renameDialog, NameTakenText);
                break;
            case FileResult.BadPath:
                AskAgain(s_renameDialog, BadNameText);
                break;
            case FileResult.NotFound:
                StopSelecting();
                Reload();
                Notice($"\"{s_renamed}\" is no longer there.");
                break;
            default:
                StopSelecting();
                Reload();
                Notice($"\"{s_renamed}\" was not renamed: {Reason(result)}.");
                break;
        }
    }

    /// <summary>
    /// Marks every row, or none when every row is marked. A folder that was not read to its
    /// end is read on first, as far as one call has the time for: what it holds past that is
    /// not marked, and a notice says so.
    /// </summary>
    private static void OnSelectAll()
    {
        bool all = s_list.GetMarks().Length == s_entries.Count;
        if (!all && s_entries.Count < s_total && s_entries.Count < MaxSelected && !Read(s_entries.Count, MaxSelected - s_entries.Count))
        {
            return;
        }

        s_list.SetAllMarks(!all);
        ShowSelection();
        if (!all && s_entries.Count < s_total)
        {
            Notice($"The first {s_entries.Count} of this folder's {s_total} entries are selected.");
        }
    }

    private static void OnSetUp()
    {
        s_setUpDialog.Show();
    }

    private static void OnSetUpDisk()
    {
        FileResult result = Storage.SetUp();
        App.Log($"set up: {Outcome(result)}");
        ShowStorage();
        if (result != FileResult.Done)
        {
            Notice(result == FileResult.NotReady ? "The disk was not set up: it is not blank." : "The disk was not set up: it refused.");
        }
    }

    /// <summary>Shows what the storage is ready for: its top folder, or why it shows none.</summary>
    private static void ShowStorage()
    {
        s_state = Storage.State;
        if (s_state == StorageState.Ready)
        {
            StopSelecting();
            Open(Storage.Root);
        }
        else
        {
            ShowNotReady();
        }
    }

    /// <summary>The screen of a storage with no volume to show: no rows, why, and Set up on a blank disk.</summary>
    private static void ShowNotReady()
    {
        s_path = Storage.Root;
        s_entries.Clear();
        s_total = 0;
        s_selecting = false;
        s_list.Marking = false;
        s_list.SetRows([]);
        s_pathLabel.SetText(RootName);

        s_folderBar.Hide();
        s_selectionBar.Hide();
        s_setUpBar.Hide();
        switch (s_state)
        {
            case StorageState.NoDisk:
                s_list.SetText(NoDiskText);
                break;
            case StorageState.Blank:
                s_list.SetText(BlankDiskText);
                s_setUpBar.Show();
                break;
            default:
                s_list.SetText(UnreadableDiskText);
                break;
        }
    }

    /// <summary>Shows a folder, from its top.</summary>
    private static void Open(string path)
    {
        s_path = path;
        if (!Read(0, PageEntries))
        {
            return;
        }

        App.Log($"open {s_path}: {s_total}");
        ShowPath();
        s_list.ShowRow(0);
    }

    /// <summary>
    /// Reads the folder shown again, after something in it changed: as much of it as was
    /// read, as far as one call has the time for. The list stays where it was.
    /// </summary>
    private static void Reload()
    {
        if (Read(0, Math.Clamp(s_entries.Count, PageEntries, MaxReloaded)))
        {
            ShowPath();
        }
    }

    /// <summary>
    /// Reads a part of the folder shown and gives each of its entries a row: in place of the
    /// rows the list has when the part starts the folder, after them otherwise. A folder that
    /// is no longer there gives way to the top one, and a storage that stopped answering to
    /// what it says of itself.
    /// </summary>
    /// <param name="first">The place in the folder of the first entry to read, from 0.</param>
    /// <param name="count">The most entries to read.</param>
    /// <returns>False when the screen was filled another way.</returns>
    private static bool Read(int first, int count)
    {
        FolderListing listing = Storage.ReadFolder(s_path, s_order, first, count);
        if (listing.Result == FileResult.NotFound && s_path != Storage.Root)
        {
            string gone = Crumbs(s_path);
            StopSelecting();
            Open(Storage.Root);
            Notice($"{gone} is no longer there.");
            return false;
        }

        if (listing.Result != FileResult.Done)
        {
            App.Log($"read {s_path}: {Outcome(listing.Result)}");
            s_state = Storage.State;
            if (s_state != StorageState.Ready)
            {
                ShowNotReady();
                return false;
            }

            StopSelecting();
            s_entries.Clear();
            s_total = 0;
            s_list.SetText(EmptyFolderText);
            s_list.SetRows([]);
            s_select.Enabled = false;
            Notice($"This folder was not read: {Reason(listing.Result)}.");
            return false;
        }

        if (first == 0)
        {
            s_entries.Clear();
        }

        List<ListRow> rows = [];
        foreach (FolderEntry listed in listing.Entries)
        {
            Entry entry = new(listed);
            s_entries.Add(entry);
            rows.Add(new ListRow(entry.Icon, entry.Name, entry.Kind, entry.Detail));
        }

        s_total = (int)listing.Total;
        if (first > 0)
        {
            s_list.AddRows(rows);
            return true;
        }

        s_list.SetText(EmptyFolderText);
        s_list.SetRows(rows);
        s_select.Enabled = rows.Count > 0;
        return true;
    }

    /// <summary>Where the folder shown is, from the top folder: "Phone > Documents > Notes".</summary>
    private static void ShowPath()
    {
        s_pathLabel.SetText(TextFormats.Tail(Crumbs(s_path), PathColumns));
    }

    /// <summary>
    /// Scrolls the list to the entry of that name. An entry the folder has further than what
    /// was read is looked for a part at a time, as far as one call has the time for.
    /// </summary>
    private static void ShowEntry(string name)
    {
        int index = 0;
        while (true)
        {
            for (; index < s_entries.Count; index++)
            {
                if (string.Equals(s_entries[index].Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    s_list.ShowRow(index);
                    return;
                }
            }

            if (s_entries.Count >= s_total || s_entries.Count >= MaxReloaded || !Read(s_entries.Count, PageEntries))
            {
                return;
            }
        }
    }

    private static void StartSelecting()
    {
        s_selecting = true;
        s_list.Marking = true;
        ShowBar(s_selectionBar);
        ShowSelection();
    }

    private static void StopSelecting()
    {
        s_selecting = false;
        s_list.Marking = false;
        ShowBar(s_folderBar);
        ShowPath();
    }

    /// <summary>How many rows are marked, and what the bar can do with that many.</summary>
    private static void ShowSelection()
    {
        int count = s_list.GetMarks().Length;
        s_pathLabel.SetText(count == 0 ? SelectText : $"{count} selected");
        s_delete.Enabled = count > 0;
        s_rename.Enabled = count == 1;
        s_selectAll.SetText(count > 0 && count == s_entries.Count ? NoneText : AllText);
    }

    /// <summary>Shows one of the three bars, and hides the two others.</summary>
    private static void ShowBar(Element bar)
    {
        s_folderBar.Hide();
        s_selectionBar.Hide();
        s_setUpBar.Hide();
        bar.Show();
    }

    /// <summary>
    /// The row a tap or a hold landed on, or -1 when the folder has no such entry. The row
    /// does not stay lit: nothing here is chosen by a tap alone.
    /// </summary>
    private static int TakeTappedRow()
    {
        int index = s_list.SelectedIndex;
        s_list.SelectedIndex = -1;
        return index < s_entries.Count ? index : -1;
    }

    /// <summary>Opens a dialog that asked for a name again, with why the name was not taken.</summary>
    private static void AskAgain(Element dialog, string problem)
    {
        dialog.SetText(problem);
        dialog.Show();
    }

    private static void Notice(string text)
    {
        s_noticeDialog.SetText(text);
        s_noticeDialog.Show();
    }

    /// <summary>
    /// Why a text typed for a name is not one the storage is asked about, or null. A name with
    /// a "/" would be a path, and name something in another folder.
    /// </summary>
    private static string? ProblemOf(string name)
    {
        if (name.Length == 0)
        {
            return NoNameText;
        }

        return name.Contains('/') || name.Contains('\\') ? BadNameText : null;
    }

    private static string Crumbs(string path)
    {
        return path == Storage.Root ? RootName : $"{RootName}{path.Replace("/", CrumbSeparator)}";
    }

    private static string Join(string folder, string name)
    {
        return folder == Storage.Root ? $"{Storage.Root}{name}" : $"{folder}/{name}";
    }

    private static string Parent(string path)
    {
        int last = path.LastIndexOf('/');
        return last <= 0 ? Storage.Root : path.Substring(0, last);
    }

    /// <summary>Why a request did not go through, in words that end a sentence.</summary>
    private static string Reason(FileResult result)
    {
        switch (result)
        {
            case FileResult.NotFound:
                return "the folder it is in is no longer there";
            case FileResult.BadPath:
                return "the volume cannot hold that name";
            case FileResult.NotReady:
                return "the storage is not ready";
            default:
                return "the disk refused";
        }
    }

    /// <summary>What became of a request, for a line of the log.</summary>
    private static string Outcome(FileResult result)
    {
        switch (result)
        {
            case FileResult.Done:
                return "done";
            case FileResult.NotFound:
                return "not found";
            case FileResult.AlreadyExists:
                return "already exists";
            case FileResult.BadPath:
                return "bad path";
            case FileResult.NotReady:
                return "not ready";
            case FileResult.NoApp:
                return "no app";
            default:
                return "failed";
        }
    }
}
