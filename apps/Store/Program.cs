// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;
using System.Collections.Generic;
using GlieseOS.Sdk;

namespace Store;

/// <summary>
/// The Store: the apps of the online repository, and the ones installed on the phone. The
/// screen is Store.xml, in two pages. This class fills them and answers their events.
/// <para>
/// The first page lists the apps, the ones that have an update first, under a line that says
/// what the Store is doing, which apps have an update, or where the apps come from. A tap on a
/// row shows the second, the app's own: a button that installs the app, updates it or opens it,
/// what the app is, what the repository and the phone say of it, and what it can reach of the
/// system. Back gives the list back.
/// </para>
/// <para>
/// The repository's list is read when the Store starts, and again each time its screen comes
/// back: a phone keeps the Store open after Home, and a version published meanwhile shows.
/// </para>
/// <para>
/// The phone waits while the system downloads. The Store says what it is about to do, and
/// does it from its timer once the phone has shown the words. While an app is installed, the
/// system fills the app's button as the install goes.
/// </para>
/// <para>
/// Nothing is installed before a dialog says what the app can reach of the system and is
/// answered, and nothing is removed, and no disk set up, before a dialog says so.
/// </para>
/// </summary>
internal static class Program
{
    /// <summary>How often the Store looks for work it said it would do, in milliseconds.</summary>
    private const int WorkPeriod = 100;

    /// <summary>How many characters of the phone's font the status line has room for across the screen.</summary>
    private const int StatusColumns = 42;

    /// <summary>How many characters the title of a page has room for: it is twice the font's size.</summary>
    private const int TitleColumns = 21;

    private const string ReadingText = "Reading the list of apps...";
    private const string NoAppText = "No app to show.\nRefresh reads the repository's list again.";
    private const string InstallText = "Install";
    private const string UpdateText = "Update";
    private const string OpenText = "Open";
    private const string InstallingText = "Installing...";
    private const string UpdatingText = "Updating...";
    private const string InstalledText = "Installed";
    private const string BuiltInText = "Built in";
    private const string NotSaidText = "Not said";

    private const string SchemeEnd = "://";

    // The elements of the first page, the list of the apps.
    private static Element s_storePage;
    private static Element s_status;
    private static Element s_list;
    private static Element s_refresh;

    // The elements of the second page, an app's own.
    private static Element s_appPage;
    private static Element s_action;
    private static Element s_description;
    private static Element s_version;
    private static Element s_size;
    private static Element s_author;
    private static Element s_state;
    private static Element s_reach;
    private static Element s_appBar;

    private static Element s_installDialog;
    private static Element s_updateDialog;
    private static Element s_removeDialog;
    private static Element s_setUpDialog;
    private static Element s_noticeDialog;

    /// <summary>The apps shown, in the order of their rows.</summary>
    private static PackageInfo[] s_packages = [];

    /// <summary>The name of the app whose page is shown, null while the list is.</summary>
    private static string? s_selected;

    /// <summary>What the status line says while the Store does nothing and no app has an update: where the apps come from, or why the list was not read.</summary>
    private static string s_source = string.Empty;

    /// <summary>The list was read the last time it was asked for.</summary>
    private static bool s_isRead;

    private static PendingWork s_work;

    /// <summary>The name of the app that is about to be installed, and the one under its tile.</summary>
    private static string s_target = string.Empty;
    private static string s_targetTitle = string.Empty;

    /// <summary>The phone has shown what the work is: the next tick does it.</summary>
    private static bool s_announced;

    /// <summary>What the system calls once, when the app is loaded.</summary>
    public static void Start()
    {
        s_storePage = App.Find("store");
        s_status = App.Find("status");
        s_list = App.Find("apps");
        s_refresh = App.Find("refresh");
        s_appPage = App.Find("app");
        s_action = App.Find("action");
        s_description = App.Find("description");
        s_version = App.Find("version");
        s_size = App.Find("size");
        s_author = App.Find("author");
        s_state = App.Find("state");
        s_reach = App.Find("reach");
        s_appBar = App.Find("app-bar");
        s_installDialog = App.Find("install-dialog");
        s_updateDialog = App.Find("update-dialog");
        s_removeDialog = App.Find("remove-dialog");
        s_setUpDialog = App.Find("set-up-dialog");
        s_noticeDialog = App.Find("notice-dialog");

        App.On("tap", OnTap);
        App.On("back", OnBack);
        App.On("refresh", OnRefresh);
        App.On("show", OnShow);
        App.On("action", OnAction);
        App.On("install-app", OnInstallApp);
        App.On("remove", OnRemove);
        App.On("remove-app", OnRemoveApp);
        App.On("set-up-disk", OnSetUpDisk);
        App.Every(WorkPeriod, OnTick);

        // What the phone has shows at once; the repository's list once it is read.
        s_list.SetText(NoAppText);
        ShowPackages();
        Say(ReadingText);
        Announce(PendingWork.Refresh);
    }

    /// <summary>A tap on a row shows the page of its app.</summary>
    private static void OnTap()
    {
        int index = s_list.SelectedIndex;
        if (index < 0 || index >= s_packages.Length)
        {
            return;
        }

        s_selected = s_packages[index].Name;
        ShowApp();
    }

    /// <summary>Back leaves an app's page for the list, and the Store when the list is shown.</summary>
    private static void OnBack()
    {
        // An install that was accepted is about to start, on the page's button.
        if (s_work == PendingWork.Install)
        {
            return;
        }

        if (s_selected is null)
        {
            App.Leave();
            return;
        }

        ShowStore();
    }

    private static void OnRefresh()
    {
        if (s_work == PendingWork.None)
        {
            Say(ReadingText);
            Announce(PendingWork.Refresh);
        }
    }

    /// <summary>
    /// The Store is shown again: the list is read again. A dialog that asks to install is of the
    /// list before, whose app may have another version by then: it is closed.
    /// </summary>
    private static void OnShow()
    {
        s_installDialog.Hide();
        s_updateDialog.Hide();
        OnRefresh();
    }

    /// <summary>The button of an app's page: Install or Update for an app the repository has more of than the phone, Open otherwise.</summary>
    private static void OnAction()
    {
        int index = Selected();
        if (index < 0 || s_work != PendingWork.None)
        {
            return;
        }

        PackageInfo package = s_packages[index];
        if (package.State == PackageState.Available || CanUpdate(package))
        {
            AskToInstall(package);
            return;
        }

        PackageResult result = Packages.Open(package.Name);
        if (result != PackageResult.Done)
        {
            Notice($"{package.DisplayName} was not opened: {Reason(result)}.");
        }
    }

    /// <summary>
    /// Install or Update: a dialog says what the app is and what it can reach first. On a disk
    /// with no volume, a dialog offers to set it up instead: an app is installed on the
    /// phone's storage.
    /// </summary>
    private static void AskToInstall(PackageInfo package)
    {
        switch (Storage.State)
        {
            case StorageState.Ready:
                break;
            case StorageState.Blank:
                s_setUpDialog.Show();
                return;
            case StorageState.NoDisk:
                Notice("Apps are installed on the phone's storage, and the phone has no disk.");
                return;
            default:
                Notice("Apps are installed on the phone's storage, and its disk holds something the phone does not read. It is left as it is.");
                return;
        }

        bool update = package.State == PackageState.Installed;
        string what = update ? $"Update {package.DisplayName} to {package.Version}?" : $"Install {package.DisplayName} {package.Version}?";
        Element dialog = update ? s_updateDialog : s_installDialog;
        dialog.SetText($"{what}\n{TextFormats.Size(package.Size)}, by {package.Author}\n{Reach(package)}");
        dialog.Show();
    }

    /// <summary>The install dialog was accepted, or the update one: the button says so, and the timer installs.</summary>
    private static void OnInstallApp()
    {
        int index = Selected();
        if (index >= 0 && s_work == PendingWork.None)
        {
            PackageInfo package = s_packages[index];
            s_target = package.Name;
            s_targetTitle = package.DisplayName;
            s_action.SetText(package.State == PackageState.Installed ? UpdatingText : InstallingText);
            Announce(PendingWork.Install);
        }
    }

    /// <summary>The set-up dialog was accepted: a volume on the blank disk, then the install dialog.</summary>
    private static void OnSetUpDisk()
    {
        FileResult result = Storage.SetUp();
        App.Log($"set up: {(result == FileResult.Done ? "done" : "failed")}");
        if (result != FileResult.Done)
        {
            Notice(result == FileResult.NotReady ? "The disk was not set up: it is not blank." : "The disk was not set up: it refused.");
            return;
        }

        int index = Selected();
        if (index >= 0)
        {
            AskToInstall(s_packages[index]);
        }
    }

    private static void OnRemove()
    {
        int index = Selected();
        if (index < 0 || s_work != PendingWork.None)
        {
            return;
        }

        PackageInfo package = s_packages[index];

        s_removeDialog.SetText($"Remove {package.DisplayName}?\nIts app ends and its tile goes. The Store can install it again.");
        s_removeDialog.Show();
    }

    /// <summary>The remove dialog was accepted.</summary>
    private static void OnRemoveApp()
    {
        int index = Selected();
        if (index < 0)
        {
            return;
        }

        PackageInfo package = s_packages[index];

        PackageResult result = Packages.Remove(package.Name);
        App.Log($"remove {package.Name}: {Outcome(result)}");
        ShowPackages();
        if (result != PackageResult.Done)
        {
            Notice($"{package.DisplayName} was not removed: {Reason(result)}.");
        }
    }

    /// <summary>
    /// The Store's timer. Work that was announced waits for one tick, so that a pass of the
    /// phone has drawn the words, and is done at the next.
    /// </summary>
    private static void OnTick()
    {
        if (s_work == PendingWork.None)
        {
            return;
        }

        if (!s_announced)
        {
            s_announced = true;
            return;
        }

        PendingWork work = s_work;
        s_work = PendingWork.None;
        s_refresh.Enabled = true;
        if (work == PendingWork.Refresh)
        {
            Refresh();
        }
        else
        {
            Install();
        }
    }

    /// <summary>Notes what the Store is about to do, which its screen says already: the timer does it.</summary>
    private static void Announce(PendingWork work)
    {
        s_work = work;
        s_announced = false;
        s_refresh.Enabled = false;
    }

    private static void Refresh()
    {
        PackageResult result = Packages.Refresh();
        App.Log($"refresh: {Outcome(result)}");
        s_isRead = result == PackageResult.Done;

        string from = Packages.Repository;
        int scheme = from.IndexOf(SchemeEnd, StringComparison.Ordinal);
        from = scheme < 0 ? from : from.Substring(scheme + SchemeEnd.Length);
        switch (result)
        {
            case PackageResult.Done:
                s_source = $"From {from}";
                break;
            case PackageResult.NoNetwork:
                s_source = "The phone has no network.";
                break;
            case PackageResult.Invalid:
                s_source = "The repository's list is not valid.";
                break;
            default:
                s_source = "The repository did not answer.";
                break;
        }

        ShowPackages();
    }

    /// <summary>Installs the app that was accepted. The system fills the page's button as it goes.</summary>
    private static void Install()
    {
        PackageResult result = Packages.Install(s_target, s_action);
        App.Log($"install {s_target}: {Outcome(result)}");
        ShowPackages();
        if (result != PackageResult.Done)
        {
            Notice($"{s_targetTitle} was not installed: {Reason(result)}.");
        }
    }

    /// <summary>
    /// Fills the list with the apps as they are now, and the page of the app that is shown
    /// with what it is now. An app that is no longer listed gives the list back.
    /// </summary>
    private static void ShowPackages()
    {
        s_packages = UpdatesFirst(Packages.All(), out int updates);

        List<ListRow> rows = [];
        foreach (PackageInfo package in s_packages)
        {
            rows.Add(new ListRow(RowIcon.App, package.DisplayName, package.Description, Detail(package)));
        }

        s_list.SetRows(rows);
        if (s_work == PendingWork.None)
        {
            Say(s_isRead && updates > 0 ? UpdatesText(updates) : s_source);
        }

        if (s_selected is not null)
        {
            ShowApp();
        }
    }

    /// <summary>The packages with the ones that have an update before the others, which keep their order.</summary>
    /// <param name="updates">Takes how many have an update.</param>
    private static PackageInfo[] UpdatesFirst(PackageInfo[] packages, out int updates)
    {
        List<PackageInfo> sorted = [];
        foreach (PackageInfo package in packages)
        {
            if (CanUpdate(package))
            {
                sorted.Add(package);
            }
        }

        updates = sorted.Count;
        foreach (PackageInfo package in packages)
        {
            if (!CanUpdate(package))
            {
                sorted.Add(package);
            }
        }

        return sorted.ToArray();
    }

    /// <summary>What the status line says when apps have an update. They are the first of the list.</summary>
    private static string UpdatesText(int updates)
    {
        return updates == 1 ? $"{s_packages[0].DisplayName} has an update" : $"{updates} apps have an update";
    }

    /// <summary>The page of the app selected, with what can be done to an app in its state.</summary>
    private static void ShowApp()
    {
        int index = Selected();
        if (index < 0)
        {
            ShowStore();
            return;
        }

        PackageInfo package = s_packages[index];
        s_appPage.SetText(TextFormats.Head(package.DisplayName, TitleColumns));
        s_action.SetText(package.State == PackageState.Available ? InstallText : CanUpdate(package) ? UpdateText : OpenText);
        s_description.SetText(package.Description);
        s_version.SetText(Said(package.Version.Length == 0 ? package.InstalledVersion : package.Version));
        s_size.SetText(package.Size == 0 ? NotSaidText : TextFormats.Size(package.Size));
        s_author.SetText(Said(package.Author));
        s_state.SetText(StateOf(package));
        s_reach.SetText(Reach(package));

        // Only what was installed can be removed.
        if (package.State == PackageState.Installed)
        {
            s_appBar.Show();
        }
        else
        {
            s_appBar.Hide();
        }

        s_appPage.Show();
    }

    /// <summary>The list of the apps, with no row selected.</summary>
    private static void ShowStore()
    {
        s_selected = null;
        s_list.SelectedIndex = -1;
        s_storePage.Show();
    }

    /// <summary>Sets the status line, cut to what the screen has room for.</summary>
    private static void Say(string text)
    {
        s_status.SetText(TextFormats.Head(text, StatusColumns));
    }

    private static void Notice(string text)
    {
        s_noticeDialog.SetText(text);
        s_noticeDialog.Show();
    }

    /// <summary>The place of the app selected among the apps shown, -1 when none is, or it is no longer listed.</summary>
    private static int Selected()
    {
        for (int i = 0; i < s_packages.Length; i++)
        {
            if (s_packages[i].Name == s_selected)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>Whether the repository offers another version of an app than the one installed.</summary>
    private static bool CanUpdate(PackageInfo package)
    {
        return package.State == PackageState.Installed && package.Version.Length > 0 && package.Version != package.InstalledVersion;
    }

    /// <summary>What the right of an app's row says: its state, or the size of its download.</summary>
    private static string Detail(PackageInfo package)
    {
        switch (package.State)
        {
            case PackageState.Installed:
                return CanUpdate(package) ? UpdateText : InstalledText;
            case PackageState.BuiltIn:
                return BuiltInText;
            default:
                return package.Size == 0 ? string.Empty : TextFormats.Size(package.Size);
        }
    }

    /// <summary>What the phone has of an app, for a row of its page.</summary>
    private static string StateOf(PackageInfo package)
    {
        switch (package.State)
        {
            case PackageState.Installed:
                return CanUpdate(package) ? $"{package.InstalledVersion} installed" : InstalledText;
            case PackageState.BuiltIn:
                return "Part of the system";
            default:
                return "Not installed";
        }
    }

    /// <summary>A text of a package, or that its package does not say.</summary>
    private static string Said(string text)
    {
        return text.Length == 0 ? NotSaidText : text;
    }

    /// <summary>What an app can reach of the system, in a sentence: the interfaces its package asks for.</summary>
    private static string Reach(PackageInfo package)
    {
        if (package.Uses.Length == 0)
        {
            return "It reaches nothing outside its own screen.";
        }

        List<string> reached = [];
        foreach (string name in package.Uses)
        {
            reached.Add(InterfaceText(name));
        }

        return $"It can reach: {string.Join(", ", reached)}.";
    }

    /// <summary>What an interface of the system gives an app, in a few words. An interface the Store does not know by its name.</summary>
    private static string InterfaceText(string name)
    {
        switch (name)
        {
            case "system":
                return "what the phone is";
            case "settings":
                return "the phone's settings and its network address";
            case "bluetooth":
                return "the phone paired with the device";
            case "notifications":
                return "what the notifications of your paired phone say";
            case "alarms":
                return "the alarms and the timer";
            case "wifi":
                return "the WiFi networks around and the one the device is on";
            case "memory":
                return "the memory's figures";
            case "processes":
                return "the apps that run";
            case "storage":
                return "your folders and files";
            case "packages":
                return "the phone's apps";
            case "wasm4":
                return "a game console";
            default:
                return name;
        }
    }

    /// <summary>Why a request did not go through, in words that end a sentence.</summary>
    private static string Reason(PackageResult result)
    {
        switch (result)
        {
            case PackageResult.NoNetwork:
                return "the phone has no network";
            case PackageResult.Unreachable:
                return "the repository did not answer";
            case PackageResult.Invalid:
                return "the package the repository gave is not valid";
            case PackageResult.NotFound:
                return "it is no longer there";
            case PackageResult.PartOfSystem:
                return "it is part of the system";
            case PackageResult.NoStorage:
                return "the phone's storage is not ready";
            default:
                return "the disk refused";
        }
    }

    /// <summary>What became of a request, for a line of the log.</summary>
    private static string Outcome(PackageResult result)
    {
        switch (result)
        {
            case PackageResult.Done:
                return "done";
            case PackageResult.NoNetwork:
                return "no network";
            case PackageResult.Unreachable:
                return "unreachable";
            case PackageResult.Invalid:
                return "invalid";
            case PackageResult.NotFound:
                return "not found";
            case PackageResult.PartOfSystem:
                return "part of the system";
            case PackageResult.NoStorage:
                return "no storage";
            default:
                return "failed";
        }
    }
}
