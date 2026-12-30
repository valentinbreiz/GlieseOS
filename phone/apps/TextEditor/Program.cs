// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using PegasiOS.Sdk;

namespace TextEditor;

/// <summary>
/// The Text Editor: a text of the phone's storage, which the screen's TextArea shows and the
/// keyboard changes. The screen is TextEditor.xml; this class fills it and answers its events.
/// <para>
/// Opened from its tile, it starts a new text, which Save puts in Documents under a name a
/// dialog asks for. Files has the system open a text in it (the endings its package.xml names),
/// and Save then writes the file again. Back, New and opening another file ask first when the
/// text has changes that were not saved.
/// </para>
/// <para>
/// The text never passes through the app: the system puts a file's text in the text area and
/// writes it back (Storage.LoadText, Storage.SaveText). A text of 64 KiB would cost the app
/// some 15 million instructions each way, of the 20 million a call may run.
/// </para>
/// </summary>
internal static class Program
{
    private const string NewTitle = "New text";

    /// <summary>Where Save puts a new text.</summary>
    private const string Folder = "/Documents";

    /// <summary>What a new text's name ends with when the name has no ending of its own.</summary>
    private const string DefaultEnding = ".txt";

    /// <summary>How many characters of the screen's title fit across it.</summary>
    private const int TitleColumns = 20;

    private const string Ellipsis = "...";

    private const string NoNameText = "Type a name.";
    private const string NameTakenText = "Documents has something of that name already.";
    private const string BadNameText = "A name cannot hold any of / \\ \" * : < > ? | and cannot end with a dot.";

    // The elements of the layout.
    private static Element s_page;
    private static Element s_text;
    private static Element s_save;
    private static Element s_saveAsDialog;
    private static Element s_saveAsName;
    private static Element s_discardDialog;
    private static Element s_noticeDialog;

    /// <summary>The path of the file the text is, empty for a new text.</summary>
    private static string s_path = string.Empty;

    /// <summary>The text has changes that were not saved.</summary>
    private static bool s_changed;

    /// <summary>What the discard dialog goes on with once it is answered.</summary>
    private static Next s_next;

    /// <summary>The file to open once the changes are discarded.</summary>
    private static string s_nextPath = string.Empty;

    /// <summary>What comes after the changes are discarded.</summary>
    private enum Next
    {
        Leave,
        NewText,
        OpenFile
    }

    /// <summary>What the system calls once, when the app is loaded.</summary>
    public static void Start()
    {
        s_page = App.Find("document");
        s_text = App.Find("text");
        s_save = App.Find("save");
        s_saveAsDialog = App.Find("save-as-dialog");
        s_saveAsName = App.Find("save-as-name");
        s_discardDialog = App.Find("discard-dialog");
        s_noticeDialog = App.Find("notice-dialog");

        App.On("open", OnOpen);
        App.On("changed", OnChanged);
        App.On("save", OnSave);
        App.On("save-as", OnSaveAs);
        App.On("new", OnNew);
        App.On("discard", OnDiscard);
        App.On("back", OnBack);

        ShowDocument();
    }

    /// <summary>The system gives the app a file to open: Files had a text tapped.</summary>
    private static void OnOpen()
    {
        string path = App.OpenedFile;
        if (s_changed)
        {
            AskToDiscard(Next.OpenFile, path);
            return;
        }

        Load(path);
    }

    /// <summary>Keys changed the text.</summary>
    private static void OnChanged()
    {
        if (!s_changed)
        {
            s_changed = true;
            ShowDocument();
        }
    }

    /// <summary>Save writes the file again, and asks for a name for a new text.</summary>
    private static void OnSave()
    {
        if (s_path.Length == 0)
        {
            AskForName(string.Empty, string.Empty);
            return;
        }

        FileResult result = Write(s_path, true);
        if (result != FileResult.Done)
        {
            Notice($"{Name(s_path)} was not saved: {Reason(result)}.");
        }
    }

    /// <summary>The save dialog was answered: the new text goes in Documents under that name.</summary>
    private static void OnSaveAs()
    {
        string name = s_saveAsName.GetText().Trim();
        if (name.Length == 0)
        {
            AskForName(name, NoNameText);
            return;
        }

        if (name.Contains('/') || name.Contains('\\'))
        {
            AskForName(name, BadNameText);
            return;
        }

        // A name with no ending of its own is a text's.
        if (name.LastIndexOf('.') <= 0)
        {
            name += DefaultEnding;
        }

        FileResult result = Write($"{Folder}/{name}", false);
        switch (result)
        {
            case FileResult.Done:
                return;
            case FileResult.AlreadyExists:
                AskForName(name, NameTakenText);
                return;
            case FileResult.BadPath:
                AskForName(name, BadNameText);
                return;
            case FileResult.NotFound:
                Notice("The text was not saved: the phone's storage has no Documents folder.");
                return;
            default:
                Notice($"The text was not saved: {Reason(result)}.");
                return;
        }
    }

    /// <summary>New starts a new text, once the changes of this one are saved or discarded.</summary>
    private static void OnNew()
    {
        if (s_changed)
        {
            AskToDiscard(Next.NewText, string.Empty);
            return;
        }

        NewText();
    }

    /// <summary>Back leaves the app, once the changes of the text are saved or discarded.</summary>
    private static void OnBack()
    {
        if (s_changed)
        {
            AskToDiscard(Next.Leave, string.Empty);
            return;
        }

        App.Leave();
    }

    /// <summary>The changes are discarded: the app goes on with what asked.</summary>
    private static void OnDiscard()
    {
        App.Log($"discard {Title()}");
        s_changed = false;
        switch (s_next)
        {
            case Next.OpenFile:
                Load(s_nextPath);
                break;
            case Next.NewText:
                NewText();
                break;
            default:
                // The app stays loaded: it shows the file as it is kept the next time it is opened.
                if (s_path.Length == 0)
                {
                    NewText();
                }
                else
                {
                    Load(s_path);
                }

                App.Leave();
                break;
        }
    }

    /// <summary>Shows a text file. One that cannot be read leaves the text shown as it was.</summary>
    private static void Load(string path)
    {
        FileResult result = Storage.LoadText(path, s_text);
        App.Log($"open {path}: {(result == FileResult.Done ? "done" : Reason(result))}");
        if (result != FileResult.Done)
        {
            Notice($"{Name(path)} was not opened: {Reason(result)}.");
            return;
        }

        s_path = path;
        s_changed = false;
        ShowDocument();
    }

    private static void NewText()
    {
        s_text.SetText(string.Empty);
        s_path = string.Empty;
        s_changed = false;
        App.Log("new text");
        ShowDocument();
    }

    /// <summary>Writes the text to a file. The text is that file's once it is written.</summary>
    /// <param name="replace">Whether the text takes the place of a file that has the path.</param>
    private static FileResult Write(string path, bool replace)
    {
        FileResult result = Storage.SaveText(path, s_text, replace);
        App.Log($"save {path}: {(result == FileResult.Done ? "done" : Reason(result))}");
        if (result == FileResult.Done)
        {
            s_path = path;
            s_changed = false;
            ShowDocument();
        }

        return result;
    }

    /// <summary>The title says which file the text is, and Save can be tapped while it has changes.</summary>
    private static void ShowDocument()
    {
        s_page.SetText(Title());
        s_save.Enabled = s_changed;
    }

    /// <summary>The name of the text's file, cut to the screen's width, or what a new text is called.</summary>
    private static string Title()
    {
        string name = s_path.Length == 0 ? NewTitle : Name(s_path);
        return name.Length <= TitleColumns ? name : name.Substring(0, TitleColumns - Ellipsis.Length) + Ellipsis;
    }

    private static void AskToDiscard(Next next, string path)
    {
        s_next = next;
        s_nextPath = path;
        s_discardDialog.SetText($"The changes to {Title()} were not saved.");
        s_discardDialog.Show();
    }

    /// <summary>Opens the dialog that asks for a new text's name, with why a name was not taken when one was not.</summary>
    private static void AskForName(string name, string why)
    {
        s_saveAsName.SetText(name);
        s_saveAsDialog.SetText(why.Length == 0 ? "In Documents." : why);
        s_saveAsDialog.Show();
    }

    private static void Notice(string message)
    {
        s_noticeDialog.SetText(message);
        s_noticeDialog.Show();
    }

    /// <summary>The name a path ends with.</summary>
    private static string Name(string path)
    {
        return path.Substring(path.LastIndexOf('/') + 1);
    }

    /// <summary>Why a request on the storage did not go through, in a few words.</summary>
    private static string Reason(FileResult result)
    {
        switch (result)
        {
            case FileResult.NotFound:
                return "it is no longer there";
            case FileResult.TooLarge:
                return "a text is 64 KB at most";
            case FileResult.NotText:
                return "it holds something else than a text";
            case FileResult.BadPath:
                return "the volume cannot hold that name";
            case FileResult.NotReady:
                return "the storage is not ready";
            case FileResult.AlreadyExists:
                return "something has that name already";
            default:
                return "the disk refused";
        }
    }
}
