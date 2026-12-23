using System;
using System.Collections.Generic;
using GlieseOS.Layout;

namespace GlieseOS.Apps;

/// <summary>
/// Stands in for Files' module (PegasiOS, apps/Files/Program.cs): it fills Files.xml and
/// answers its events, as that code does. The folders and the files are samples kept here, in
/// memory, where the module asks the storage: the watch has none yet, and what is made or
/// deleted here is so until the app is left.
/// <para>
/// The watch has no keyboard yet. A dialog that asks for a name comes with one in its field:
/// "New folder", or the name of what is renamed.
/// </para>
/// </summary>
internal sealed class FilesSample : IWatchApp
{
    private const string Root = "/";
    private const string RootName = "Phone";
    private const string CrumbSeparator = " > ";

    private const string EmptyFolderText = "This folder is empty.";
    private const string SelectText = "Tap what to select";
    private const string NameTakenText = "Something in this folder has that name already.";
    private const string ByNameText = "By name";
    private const string BySizeText = "By size";
    private const string AllText = "All";
    private const string NoneText = "None";
    private const string NewFolderName = "New folder";

    /// <summary>The sample storage: what each folder holds, by the folder's path.</summary>
    private readonly Dictionary<string, List<FileEntry>> _folders = [];

    /// <summary>The entries of the folder shown, in the order they are listed: each has a row.</summary>
    private readonly List<FileEntry> _entries = [];

    /// <summary>The names the delete dialog asked about.</summary>
    private readonly List<string> _targets = [];

    private AppHost? _app;
    private string _path = Root;
    private bool _bySize;
    private bool _selecting;

    public void Start(AppHost app)
    {
        _app = app;
        FillStorage();

        app.On("open", OnOpen);
        app.On("hold", OnHold);
        app.On("mark", ShowSelection);
        app.On("back", OnBack);
        app.On("new-folder", OnNewFolder);
        app.On("create", OnCreate);
        app.On("select", OnSelect);
        app.On("sort", OnSort);
        app.On("delete", OnDelete);
        app.On("delete-marked", OnDeleteMarked);
        app.On("rename", OnRename);
        app.On("rename-to", StopSelecting);
        app.On("select-all", OnSelectAll);
        app.On("cancel", StopSelecting);

        Open(Root);
    }

    private WatchElement Element(string id)
    {
        AppHost app = _app ?? throw new InvalidOperationException("Files was not started.");
        return app.Find(id);
    }

    /// <summary>A tap on a row: it opens a folder, and tells of a file.</summary>
    private void OnOpen()
    {
        int index = TakeTappedRow();
        if (index < 0)
        {
            return;
        }

        FileEntry entry = _entries[index];
        if (entry.IsFolder)
        {
            Open(Join(_path, entry.Name));
            return;
        }

        string size = entry.Size >= 1024 ? $"{entry.Detail} ({entry.Size} bytes)" : entry.Detail;
        WatchElement details = Element("details-dialog");
        details.SetText($"{entry.Name}\n{entry.Kind}, {size}\nIn {Crumbs(_path)}");
        details.Show();
    }

    /// <summary>A finger stayed on a row: a selection starts, with that row in it.</summary>
    private void OnHold()
    {
        int index = TakeTappedRow();
        if (index < 0)
        {
            return;
        }

        StartSelecting();
        Element("entries").SetMark(index, true);
        ShowSelection();
    }

    /// <summary>Back: out of a selection, then to the folder above, with the folder that was left in sight. From the top folder it leaves the app.</summary>
    private void OnBack()
    {
        if (_selecting)
        {
            StopSelecting();
            return;
        }

        if (_path == Root)
        {
            _app?.Leave();
            return;
        }

        string left = _path.Substring(_path.LastIndexOf('/') + 1);
        Open(Parent(_path));
        ShowEntry(left);
    }

    private void OnNewFolder()
    {
        Element("new-folder-dialog").SetText(string.Empty);
        Element("new-folder-name").SetText(NewFolderName);
        Element("new-folder-dialog").Show();
    }

    /// <summary>The new folder's name was accepted. A name the folder has already is asked for again.</summary>
    private void OnCreate()
    {
        string name = Element("new-folder-name").GetText().Trim();
        List<FileEntry> folder = _folders[_path];
        for (int i = 0; i < folder.Count; i++)
        {
            if (folder[i].Name == name)
            {
                WatchElement dialog = Element("new-folder-dialog");
                dialog.SetText(NameTakenText);
                dialog.Show();
                return;
            }
        }

        folder.Add(new FileEntry(name, RowIcon.Folder, "Folder", 0));
        _folders[Join(_path, name)] = [];
        _app?.Log($"create {Join(_path, name)}");
        Read();
        ShowPath();
        ShowEntry(name);
    }

    private void OnSelect()
    {
        if (_entries.Count > 0)
        {
            StartSelecting();
        }
    }

    /// <summary>The other order, which the command then names: the folder is listed again from its top.</summary>
    private void OnSort()
    {
        _bySize = !_bySize;
        Element("sort").SetText(_bySize ? BySizeText : ByNameText);
        Open(_path);
    }

    /// <summary>Says what would be deleted, and waits for the dialog's answer.</summary>
    private void OnDelete()
    {
        _targets.Clear();
        bool folders = false;
        int[] marks = Element("entries").GetMarks();
        for (int i = 0; i < marks.Length; i++)
        {
            if (marks[i] < _entries.Count)
            {
                _targets.Add(_entries[marks[i]].Name);
                folders |= _entries[marks[i]].IsFolder;
            }
        }

        if (_targets.Count == 0)
        {
            return;
        }

        string what;
        if (_targets.Count > 1)
        {
            what = folders ? $"{_targets.Count} items will be deleted, folders with all they hold." : $"{_targets.Count} items will be deleted.";
        }
        else
        {
            what = folders ? $"\"{_targets[0]}\" will be deleted with all it holds." : $"\"{_targets[0]}\" will be deleted.";
        }

        WatchElement dialog = Element("delete-dialog");
        dialog.SetText($"{what} This cannot be undone.");
        dialog.Show();
    }

    private void OnDeleteMarked()
    {
        List<FileEntry> folder = _folders[_path];
        for (int t = 0; t < _targets.Count; t++)
        {
            for (int i = 0; i < folder.Count; i++)
            {
                if (folder[i].Name == _targets[t])
                {
                    folder.RemoveAt(i);
                    break;
                }
            }

            _app?.Log($"delete {Join(_path, _targets[t])}");
        }

        _targets.Clear();
        StopSelecting();
        Read();
        ShowPath();
    }

    /// <summary>The rename dialog, with the name of the one entry that is marked.</summary>
    private void OnRename()
    {
        int[] marks = Element("entries").GetMarks();
        if (marks.Length != 1 || marks[0] >= _entries.Count)
        {
            return;
        }

        Element("rename-dialog").SetText(string.Empty);
        Element("rename-name").SetText(_entries[marks[0]].Name);
        Element("rename-dialog").Show();
    }

    /// <summary>Marks every row, or none when every row is marked.</summary>
    private void OnSelectAll()
    {
        WatchElement list = Element("entries");
        list.SetAllMarks(list.GetMarks().Length != _entries.Count);
        ShowSelection();
    }

    /// <summary>Shows a folder, from its top.</summary>
    private void Open(string path)
    {
        _path = path;
        Read();
        _app?.Log($"open {_path}: {_entries.Count}");
        ShowPath();
        Element("entries").ShowRow(0);
    }

    /// <summary>Lists the folder shown: its folders first, then its files, by name or by size.</summary>
    private void Read()
    {
        _entries.Clear();
        List<FileEntry> folder = _folders[_path];
        for (int i = 0; i < folder.Count; i++)
        {
            FileEntry entry = folder[i];
            int place = _entries.Count;
            while (place > 0 && Follows(_entries[place - 1], entry))
            {
                place--;
            }

            _entries.Insert(place, entry);
        }

        List<ListRow> rows = [];
        for (int i = 0; i < _entries.Count; i++)
        {
            FileEntry entry = _entries[i];
            rows.Add(new ListRow(entry.Icon, entry.Name, entry.Kind, entry.Detail));
        }

        WatchElement list = Element("entries");
        list.SetText(EmptyFolderText);
        list.SetRows(rows);
    }

    /// <summary>Whether an entry is listed after another.</summary>
    private bool Follows(FileEntry entry, FileEntry other)
    {
        if (entry.IsFolder != other.IsFolder)
        {
            return other.IsFolder;
        }

        if (_bySize && entry.Size != other.Size)
        {
            return entry.Size < other.Size;
        }

        return string.CompareOrdinal(entry.Name, other.Name) > 0;
    }

    private void ShowPath()
    {
        Element("path").SetText(Crumbs(_path));
    }

    /// <summary>Brings the row of the entry of that name in sight.</summary>
    private void ShowEntry(string name)
    {
        for (int i = 0; i < _entries.Count; i++)
        {
            if (_entries[i].Name == name)
            {
                Element("entries").ShowRow(i);
                return;
            }
        }
    }

    private void StartSelecting()
    {
        _selecting = true;
        Element("entries").Marking = true;
        Element("folder-bar").Hide();
        Element("selection-bar").Show();
        ShowSelection();
    }

    private void StopSelecting()
    {
        _selecting = false;
        Element("entries").Marking = false;
        Element("selection-bar").Hide();
        Element("folder-bar").Show();
        ShowPath();
    }

    /// <summary>How many rows are marked, and what the commands can do with that many.</summary>
    private void ShowSelection()
    {
        int count = Element("entries").GetMarks().Length;
        Element("path").SetText(count == 0 ? SelectText : $"{count} selected");
        Element("delete").Enabled = count > 0;
        Element("rename").Enabled = count == 1;
        Element("select-all").SetText(count > 0 && count == _entries.Count ? NoneText : AllText);
    }

    /// <summary>The row a tap or a hold landed on, or -1. The row does not stay lit: nothing here is chosen by a tap alone.</summary>
    private int TakeTappedRow()
    {
        WatchElement list = Element("entries");
        int index = list.SelectedIndex;
        list.SelectedIndex = -1;
        return index < _entries.Count ? index : -1;
    }

    /// <summary>The folders of a phone's volume, and in Documents what PegasiOS's own picture of Files shows.</summary>
    private void FillStorage()
    {
        _folders[Root] =
        [
            Folder("Documents"), Folder("Downloads"), Folder("Music"), Folder("Pictures"), Folder("Videos")
        ];
        _folders["/Documents"] =
        [
            Folder("Notes"),
            Folder("Projects"),
            new FileEntry("Backup.bin", RowIcon.File, "File", 20480),
            new FileEntry("Cosmos gen3 notes.txt", RowIcon.Text, "Text", 1229),
            new FileEntry("First boot.mp4", RowIcon.Video, "Video", 9130000),
            new FileEntry("Holiday plan.txt", RowIcon.Text, "Text", 640),
            new FileEntry("Night drive.mp3", RowIcon.Music, "Music", 4410000),
            new FileEntry("PinePhone schematic.pdf", RowIcon.Document, "Document", 2520000),
            new FileEntry("Shopping list.txt", RowIcon.Text, "Text", 212),
            new FileEntry("Wallpaper 51 Pegasi.png", RowIcon.Picture, "Picture", 1790000)
        ];
        _folders["/Documents/Notes"] = [];
        _folders["/Documents/Projects"] = [];
        _folders["/Downloads"] = [];
        _folders["/Music"] = [];
        _folders["/Pictures"] = [];
        _folders["/Videos"] = [];
    }

    private static FileEntry Folder(string name)
    {
        return new FileEntry(name, RowIcon.Folder, "Folder", 0);
    }

    private static string Crumbs(string path)
    {
        return path == Root ? RootName : $"{RootName}{path.Replace("/", CrumbSeparator)}";
    }

    private static string Join(string folder, string name)
    {
        return folder == Root ? $"{Root}{name}" : $"{folder}/{name}";
    }

    private static string Parent(string path)
    {
        int last = path.LastIndexOf('/');
        return last <= 0 ? Root : path.Substring(0, last);
    }
}
