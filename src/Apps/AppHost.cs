using System;
using System.Collections.Generic;
using GlieseOS.Layout;
using GlieseOS.Runtime.Apps;
using GlieseOS.Ui.Blocks;

namespace GlieseOS.Apps;

/// <summary>
/// An app on the watch: the elements its layout file gives it, and the code that answers
/// their events: a WebAssembly module of PegasiOS's (<see cref="Module"/>), or a class of the
/// watch, which names what it answers (<see cref="On"/>). Both reach the elements by the ids
/// the layout gives them.
/// </summary>
internal sealed class AppHost : IAppView
{
    private readonly Dictionary<string, WatchElement> _elements = [];
    private readonly Dictionary<string, Action> _handlers = [];

    /// <summary>The blocks of the screen, in the order of the layout file.</summary>
    private readonly List<Block> _blocks = [];

    private readonly TitleBlock _title;

    private string _screenTitle = string.Empty;

    /// <summary>The event raised when the screen is pulled aside, null when that leaves the app.</summary>
    private string? _onBack;

    /// <summary>The event the layout names for a file the system gives the app to open, null for none.</summary>
    public string? OnOpen { get; private set; }

    /// <summary>The app's module, null for an app that is a class of the watch.</summary>
    public WasmApp? Module { get; set; }

    /// <summary>How far the screen is scrolled, when its layout has no page.</summary>
    private int _scroll;

    /// <summary>The app's name, for the log.</summary>
    public string Name { get; }

    /// <summary>The width and the height of the watch's panel.</summary>
    public int PanelSize { get; }

    /// <summary>Something the screen shows changed: it is placed and drawn again.</summary>
    public bool Changed { get; set; } = true;

    /// <summary>The app asked to leave its screen.</summary>
    public bool Leaving { get; private set; }

    /// <summary>The page shown, null for a layout without pages.</summary>
    public PageElement? ShownPage { get; private set; }

    /// <summary>The dialog open over the screen, null for none.</summary>
    public DialogElement? Dialog { get; private set; }

    /// <summary>The list a row of which was asked in sight, null for none, and that row.</summary>
    public ListBlock? RowToShow { get; private set; }

    public int RowToShowIndex { get; private set; }

    /// <summary>The screen is lit: its background is the accent, and its text white. For what rings.</summary>
    public bool Lit { get; set; }

    /// <summary>What the app's code wants called at each pass while its screen is shown, null for nothing.</summary>
    public Action? Passed { get; set; }

    /// <summary>What the app's code wants called when the minute changes, null for nothing.</summary>
    public Action? MinuteChanged { get; set; }

    /// <summary>What the app's code wants called when the watch's place on its network changes, null for nothing.</summary>
    public Action? NetworkChanged { get; set; }

    /// <summary>What the app's code wants called at each reading of the watch's battery, null for nothing.</summary>
    public Action? BatteryChanged { get; set; }

    /// <summary>How far what is shown is scrolled: the dialog, the page, or the screen.</summary>
    public int Scroll
    {
        get
        {
            if (Dialog is not null)
            {
                return Dialog.Scroll;
            }

            return ShownPage is not null ? ShownPage.Scroll : _scroll;
        }

        set
        {
            if (Dialog is not null)
            {
                Dialog.Scroll = value;
            }
            else if (ShownPage is not null)
            {
                ShownPage.Scroll = value;
            }
            else
            {
                _scroll = value;
            }
        }
    }

    public AppHost(string name, int panelSize)
    {
        Name = name;
        PanelSize = panelSize;
        _title = new TitleBlock(this, true);
    }

    /// <summary>What the layout's root says: the screen's title, the event Back raises, and the one a file to open does.</summary>
    public void SetScreen(string title, string? onBack = null, string? onOpen = null)
    {
        OnOpen = onOpen;
        _screenTitle = title;
        _onBack = onBack;
    }

    /// <summary>Adds a block to the screen, under those it has.</summary>
    public void Add(Block block)
    {
        _blocks.Add(block);
    }

    /// <summary>Adds a page: the first is the one shown.</summary>
    public void AddPage(PageElement page)
    {
        ShownPage ??= page;
    }

    /// <summary>Gives the app's code an element by the id the layout gives it.</summary>
    /// <exception cref="InvalidOperationException">Two elements of the layout have that id.</exception>
    public void Register(string id, WatchElement element)
    {
        if (_elements.ContainsKey(id))
        {
            throw new InvalidOperationException($"The layout of {Name} has two elements with the id '{id}'.");
        }

        _elements[id] = element;
    }

    /// <summary>The element with that id in the layout.</summary>
    /// <exception cref="InvalidOperationException">The layout has none.</exception>
    public WatchElement Find(string id)
    {
        if (_elements.TryGetValue(id, out WatchElement? element))
        {
            return element;
        }

        throw new InvalidOperationException($"The layout of {Name} has no element with the id '{id}'.");
    }

    /// <summary>The element with that id, null when the layout has none: a module that asks for one is stopped.</summary>
    WatchElement? IAppView.Find(string id)
    {
        return _elements.TryGetValue(id, out WatchElement? element) ? element : null;
    }

    /// <summary>Has that code called when the layout raises that event.</summary>
    public void On(string name, Action handler)
    {
        _handlers[name] = handler;
    }

    /// <summary>Leaves the app's screen for the one it was opened from.</summary>
    public void Leave()
    {
        Leaving = true;
    }

    /// <summary>Writes a line of the app's in the kernel's log.</summary>
    public void Log(string text)
    {
        AppLog.Write(Name, text);
    }

    /// <summary>Notes that something the screen shows changed.</summary>
    public void Touch()
    {
        Changed = true;
    }

    /// <summary>Calls the app's code for an event of its layout. Nothing for an element that names none.</summary>
    public void Raise(string? name)
    {
        if (name is null)
        {
            return;
        }

        if (Module is not null)
        {
            Module.Raise(name);
            return;
        }

        if (_handlers.TryGetValue(name, out Action? handler))
        {
            handler();
            return;
        }

        Log($"no code answers '{name}'");
    }

    /// <summary>
    /// The screen was pulled aside, which is Back on the watch: it leaves a dialog first, then
    /// is the app's when its layout names an event for it, and otherwise leaves the app.
    /// </summary>
    public void Back()
    {
        if (Dialog is not null)
        {
            CloseDialog(false);
            return;
        }

        if (_onBack is not null && (_handlers.ContainsKey(_onBack) || (Module is not null && Module.HasAction(_onBack))))
        {
            Raise(_onBack);
            return;
        }

        Leave();
    }

    /// <summary>Shows a page in place of the one shown, from its top. The one shown stays where it is.</summary>
    public void ShowPage(PageElement page)
    {
        if (ReferenceEquals(page, ShownPage))
        {
            return;
        }

        page.Scroll = 0;
        ShownPage = page;
        Touch();
    }

    public void OpenDialog(DialogElement dialog)
    {
        // One with keys opens on them, at its end: the view goes no further than there is to show.
        dialog.Scroll = dialog.Field is not null && dialog.Field.Keys != FieldKeys.None ? int.MaxValue : 0;
        Dialog = dialog;
        Touch();
    }

    /// <summary>Closes the dialog that is open, and raises its event when its button that goes on was tapped.</summary>
    public void CloseDialog(bool accepted)
    {
        DialogElement? dialog = Dialog;
        if (dialog is null)
        {
            return;
        }

        Dialog = null;
        Touch();
        if (accepted)
        {
            Raise(dialog.OnAccept);
        }
    }

    /// <summary>Asks for a row of a list in sight, the next time the screen is placed.</summary>
    public void ShowRow(ListBlock list, int index)
    {
        RowToShow = list;
        RowToShowIndex = index;
        Touch();
    }

    public void ForgetRowToShow()
    {
        RowToShow = null;
    }

    /// <summary>Gives the top of the screen the time it shows.</summary>
    public void SetTime(string time)
    {
        if (time == _title.Time)
        {
            return;
        }

        _title.Time = time;
        Touch();
    }

    /// <summary>The blocks shown now, top to bottom: the open dialog's, or the screen's title and those of its page.</summary>
    public void Collect(List<Block> into)
    {
        into.Clear();
        if (Dialog is not null)
        {
            into.AddRange(Dialog.Blocks);
            return;
        }

        _title.Title = ShownPage?.Title ?? _screenTitle;
        into.Add(_title);
        for (int i = 0; i < _blocks.Count; i++)
        {
            Block block = _blocks[i];
            if (!block.Hidden && (block.Page is null || ReferenceEquals(block.Page, ShownPage)))
            {
                into.Add(block);
            }
        }
    }
}
