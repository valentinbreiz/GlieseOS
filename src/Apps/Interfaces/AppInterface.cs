// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;
using System.Collections.Generic;
using Aura.UI.Screens;
using Aura.UI.Touch;
using GlieseOS.Apps.Abi;
using GlieseOS.Wasm;

namespace GlieseOS.Apps.Interfaces;

/// <summary>
/// The "app" interface, which every app has: the functions over its own screen. An app finds
/// the elements of its layout by their id and changes what they show, names the action it
/// runs for each event of the layout, asks for timers, and writes to the log.
/// <para>
/// One is made for each app that is loaded, and keeps what the app asked for through it: the
/// elements it found, the action for each event, the timers. An element crosses the border as
/// a number only this class resolves, and an action as a number of the app's own.
/// </para>
/// </summary>
internal sealed class AppInterface
{
    public const string Name = "app";

    /// <summary>How many elements an app can hold at once: more than any layout has.</summary>
    private const int MaxElements = 256;

    private const int MaxEvents = 64;
    private const int MaxTimers = 8;

    private readonly IScreen _screen;
    private readonly AppWriter _writer;
    private readonly Action<string> _log;
    private readonly Action<string> _raise;

    /// <summary>What the system keeps for the app while it is closed.</summary>
    private readonly KeptText _kept;

    /// <summary>The elements the module found, in the order it found them: its number for one is its place here, from 1.</summary>
    private readonly List<ScreenElement> _elements = [];

    /// <summary>The action the app asked for, for each event of the layout it named.</summary>
    private readonly Dictionary<string, int> _actions = [];

    private readonly List<AppTimer> _timers = [];

    /// <summary>The timers the app asked for, in the order it did. An action of the app may add one.</summary>
    public IReadOnlyList<AppTimer> Timers => _timers;

    /// <summary>The path of the file the system gave the app to open last, empty until it gives one.</summary>
    public string OpenedFile { get; set; } = string.Empty;

    /// <param name="screen">The app's screen.</param>
    /// <param name="writer">Writes what a function returns into the app's memory.</param>
    /// <param name="log">Writes a line of the app to the kernel's log.</param>
    /// <param name="kept">What the system keeps for the app while it is closed.</param>
    /// <param name="raise">Runs the action the app asked for an event, as the layout's own events do.</param>
    public AppInterface(IScreen screen, AppWriter writer, Action<string> log, KeptText kept, Action<string> raise)
    {
        _screen = screen;
        _writer = writer;
        _log = log;
        _kept = kept;
        _raise = raise;
    }

    /// <summary>The imports of the interface, for the app it was made for.</summary>
    public WasmImports CreateImports()
    {
        WasmImports imports = new(AppAbi.Interface(Name));
        imports.AddFunction("find", 2, Find);
        imports.AddAction("set-text", 3, SetText);
        imports.AddAction("text", 2, GetText);
        imports.AddAction("set-hint", 3, SetHint);
        imports.AddAction("set-keys", 2, SetKeys);
        imports.AddAction("set-items", 3, SetItems);
        imports.AddAction("set-rows", 3, SetRows);
        imports.AddAction("add-rows", 3, AddRows);
        imports.AddAction("set-card-rows", 7, SetCardRows);
        imports.AddAction("scroll-to-top", 1, ScrollToTop);
        imports.AddAction("show-row", 2, ShowRow);
        imports.AddAction("set-marking", 2, SetMarking);
        imports.AddAction("set-mark", 3, SetMark);
        imports.AddAction("marks", 2, GetMarks);
        imports.AddAction("show", 1, Show);
        imports.AddAction("hide", 1, Hide);
        imports.AddAction("set-enabled", 2, SetEnabled);
        imports.AddAction("leave", 0, Leave);
        imports.AddFunction("selected-index", 1, GetSelectedIndex);
        imports.AddAction("select", 2, Select);
        imports.AddFunction("checked", 1, GetChecked);
        imports.AddAction("set-checked", 2, SetChecked);
        imports.AddAction("set-colors", 3, SetColors);
        imports.AddAction("on", 3, On);
        imports.AddAction("every", 2, Every);
        imports.AddAction("keep", 2, Keep);
        imports.AddAction("kept", 1, GetKept);
        imports.AddAction("log", 2, Log);
        imports.AddFunction("buttons", 1, GetButtons);
        imports.AddAction("opened-file", 1, GetOpenedFile);
        return imports;
    }

    /// <summary>The action the app asked for when the layout raises that event.</summary>
    /// <returns>False when the app asked for none.</returns>
    public bool TryGetAction(string name, out int action)
    {
        return _actions.TryGetValue(name, out action);
    }

    /// <summary>find(id, length): the number of the element with that id. An id the layout does not have stops the app.</summary>
    private int Find(Span<byte> memory, ReadOnlySpan<int> arguments)
    {
        string id = AppReader.Read(memory, arguments[0], arguments[1], "app.find");
        ScreenElement element = _screen.Find(id) ?? throw new WasmException($"app.find: the layout has no element with the id '{id}'.");

        // Found again, an element keeps its number.
        for (int i = 0; i < _elements.Count; i++)
        {
            if (ReferenceEquals(_elements[i], element))
            {
                return i + 1;
            }
        }

        if (_elements.Count >= MaxElements)
        {
            throw new WasmException($"app.find: an app holds {MaxElements} elements at most.");
        }

        _elements.Add(element);
        return _elements.Count;
    }

    /// <summary>set-text(element, text, length).</summary>
    private int SetText(Span<byte> memory, ReadOnlySpan<int> arguments)
    {
        ScreenElement element = Element(arguments[0], "app.set-text");
        string text = AppReader.Read(memory, arguments[1], arguments[2], "app.set-text", element.HoldsFileText ? StorageInterface.MaxTextBytes : AppReader.MaxLength);
        try
        {
            element.Text = text;
        }
        catch (ScreenException ex)
        {
            throw new WasmException($"app.set-text: {ex.Message}");
        }

        return 0;
    }

    /// <summary>set-hint(element, text, length): what an empty TextField shows.</summary>
    private int SetHint(Span<byte> memory, ReadOnlySpan<int> arguments)
    {
        ScreenElement element = Element(arguments[0], "app.set-hint");
        string hint = AppReader.Read(memory, arguments[1], arguments[2], "app.set-hint");
        try
        {
            element.Hint = hint;
        }
        catch (ScreenException ex)
        {
            throw new WasmException($"app.set-hint: {ex.Message}");
        }

        return 0;
    }

    /// <summary>set-keys(element, keys): what is typed in a TextField, as its place in the enum.</summary>
    private int SetKeys(Span<byte> memory, ReadOnlySpan<int> arguments)
    {
        ScreenElement element = Element(arguments[0], "app.set-keys");
        int keys = arguments[1];
        if (keys is < (int)FieldKeys.None or > (int)FieldKeys.Duration)
        {
            throw new WasmException($"app.set-keys: {keys} is not a kind of keys.");
        }

        try
        {
            element.Keys = (FieldKeys)keys;
        }
        catch (ScreenException ex)
        {
            throw new WasmException($"app.set-keys: {ex.Message}");
        }

        return 0;
    }

    /// <summary>text(element, result): what the element says or holds. The text's address and its length are written at "result".</summary>
    private int GetText(Span<byte> memory, ReadOnlySpan<int> arguments)
    {
        ScreenElement element = Element(arguments[0], "app.text");
        string text;
        try
        {
            text = element.Text;
        }
        catch (ScreenException ex)
        {
            throw new WasmException($"app.text: {ex.Message}");
        }

        _writer.WriteText(arguments[1], text, "app.text");
        return 0;
    }

    /// <summary>set-items(element, items, count): the rows of a list.</summary>
    private int SetItems(Span<byte> memory, ReadOnlySpan<int> arguments)
    {
        ScreenElement element = Element(arguments[0], "app.set-items");
        string[] items = AppReader.ReadList(memory, arguments[1], arguments[2], "app.set-items");
        try
        {
            element.SetItems(items);
        }
        catch (ScreenException ex)
        {
            throw new WasmException($"app.set-items: {ex.Message}");
        }

        return 0;
    }

    /// <summary>set-rows(element, rows, count): the rows of a list, each a picture and three texts: its title, its note, its detail.</summary>
    private int SetRows(Span<byte> memory, ReadOnlySpan<int> arguments)
    {
        ScreenElement element = Element(arguments[0], "app.set-rows");
        ListRow[] rows = AppReader.ReadRows(memory, arguments[1], arguments[2], "app.set-rows");
        try
        {
            element.SetRows(rows);
        }
        catch (ScreenException ex)
        {
            throw new WasmException($"app.set-rows: {ex.Message}");
        }

        return 0;
    }

    /// <summary>add-rows(element, rows, count): rows after the ones a list has.</summary>
    private int AddRows(Span<byte> memory, ReadOnlySpan<int> arguments)
    {
        ScreenElement element = Element(arguments[0], "app.add-rows");
        ListRow[] rows = AppReader.ReadRows(memory, arguments[1], arguments[2], "app.add-rows");
        try
        {
            element.AddRows(rows);
        }
        catch (ScreenException ex)
        {
            throw new WasmException($"app.add-rows: {ex.Message}");
        }

        return 0;
    }

    /// <summary>
    /// set-card-rows(element, rows, count, tapped, length, turned, length): the rows of a card,
    /// and the events a tap on one, and on its switch, raises.
    /// </summary>
    private int SetCardRows(Span<byte> memory, ReadOnlySpan<int> arguments)
    {
        const string Function = "app.set-card-rows";

        ScreenElement element = Element(arguments[0], Function);
        AppCardRow[] given = AppReader.ReadCardRows(memory, arguments[1], arguments[2], Function);
        Action? tapped = Raises(AppReader.Read(memory, arguments[3], arguments[4], Function));
        Action? turned = Raises(AppReader.Read(memory, arguments[5], arguments[6], Function));
        List<CardRow> rows = [];
        for (int i = 0; i < given.Length; i++)
        {
            Switch? toggle = given[i].Switch is bool on ? new Switch(on) { Changed = turned } : null;
            rows.Add(new CardRow(given[i].Title, given[i].Value, toggle, tapped));
        }

        try
        {
            element.SetCardRows(rows);
        }
        catch (ScreenException ex)
        {
            throw new WasmException($"{Function}: {ex.Message}");
        }

        return 0;
    }

    /// <summary>What raises an event of the app's own, null for one with no name.</summary>
    private Action? Raises(string name)
    {
        return name.Length == 0 ? null : () => _raise(name);
    }

    /// <summary>scroll-to-top(element): shows a page from its top, on a watch.</summary>
    private int ScrollToTop(Span<byte> memory, ReadOnlySpan<int> arguments)
    {
        ScreenElement element = Element(arguments[0], "app.scroll-to-top");
        try
        {
            element.ScrollToTop();
        }
        catch (ScreenException ex)
        {
            throw new WasmException($"app.scroll-to-top: {ex.Message}");
        }

        return 0;
    }

    /// <summary>show-row(element, index): scrolls a list no further than it takes to show a row whole.</summary>
    private int ShowRow(Span<byte> memory, ReadOnlySpan<int> arguments)
    {
        ScreenElement element = Element(arguments[0], "app.show-row");
        try
        {
            element.ShowRow(arguments[1]);
        }
        catch (ScreenException ex)
        {
            throw new WasmException($"app.show-row: {ex.Message}");
        }

        return 0;
    }

    /// <summary>set-marking(element, marking): starts the marking of a list, or stops it with 0.</summary>
    private int SetMarking(Span<byte> memory, ReadOnlySpan<int> arguments)
    {
        ScreenElement element = Element(arguments[0], "app.set-marking");
        try
        {
            element.IsMarking = arguments[1] != 0;
        }
        catch (ScreenException ex)
        {
            throw new WasmException($"app.set-marking: {ex.Message}");
        }

        return 0;
    }

    /// <summary>set-mark(element, index, marked): marks a row of a list, or clears its mark with 0. An index of -1 is every row.</summary>
    private int SetMark(Span<byte> memory, ReadOnlySpan<int> arguments)
    {
        ScreenElement element = Element(arguments[0], "app.set-mark");
        try
        {
            element.SetMark(arguments[1], arguments[2] != 0);
        }
        catch (ScreenException ex)
        {
            throw new WasmException($"app.set-mark: {ex.Message}");
        }

        return 0;
    }

    /// <summary>marks(element, result): the rows of a list that are marked. The list's address and its count are written at "result".</summary>
    private int GetMarks(Span<byte> memory, ReadOnlySpan<int> arguments)
    {
        ScreenElement element = Element(arguments[0], "app.marks");
        IReadOnlyList<int> marks;
        try
        {
            marks = element.GetMarks();
        }
        catch (ScreenException ex)
        {
            throw new WasmException($"app.marks: {ex.Message}");
        }

        _writer.Require(arguments[1], 2 * sizeof(int), "app.marks");
        int list = _writer.Allocate(sizeof(int), marks.Count * sizeof(int), "app.marks");
        for (int i = 0; i < marks.Count; i++)
        {
            _writer.WriteInt32(list + (i * sizeof(int)), marks[i], "app.marks");
        }

        _writer.WriteList(arguments[1], list, marks.Count, "app.marks");
        return 0;
    }

    /// <summary>show(element): shows a command bar, or opens a dialog.</summary>
    private int Show(Span<byte> memory, ReadOnlySpan<int> arguments)
    {
        SetShown(arguments[0], true, "app.show");
        return 0;
    }

    /// <summary>hide(element): hides a command bar, or closes a dialog.</summary>
    private int Hide(Span<byte> memory, ReadOnlySpan<int> arguments)
    {
        SetShown(arguments[0], false, "app.hide");
        return 0;
    }

    private void SetShown(int number, bool shown, string function)
    {
        ScreenElement element = Element(number, function);
        try
        {
            element.Visible = shown;
        }
        catch (ScreenException ex)
        {
            throw new WasmException($"{function}: {ex.Message}");
        }
    }

    /// <summary>set-enabled(element, enabled): whether a command can be tapped.</summary>
    private int SetEnabled(Span<byte> memory, ReadOnlySpan<int> arguments)
    {
        ScreenElement element = Element(arguments[0], "app.set-enabled");
        try
        {
            element.IsEnabled = arguments[1] != 0;
        }
        catch (ScreenException ex)
        {
            throw new WasmException($"app.set-enabled: {ex.Message}");
        }

        return 0;
    }

    /// <summary>leave(): leaves the app's screen for the one it was opened from, once the app's code has returned, and ends the app.</summary>
    private int Leave(Span<byte> memory, ReadOnlySpan<int> arguments)
    {
        _screen.Leave();
        return 0;
    }

    /// <summary>selected-index(element): the row selected in a list, or last tapped in a card, from 0, or -1.</summary>
    private int GetSelectedIndex(Span<byte> memory, ReadOnlySpan<int> arguments)
    {
        ScreenElement element = Element(arguments[0], "app.selected-index");
        try
        {
            return element.SelectedIndex;
        }
        catch (ScreenException ex)
        {
            throw new WasmException($"app.selected-index: {ex.Message}");
        }
    }

    /// <summary>select(element, index): selects a row of a list, or none with -1.</summary>
    private int Select(Span<byte> memory, ReadOnlySpan<int> arguments)
    {
        ScreenElement element = Element(arguments[0], "app.select");
        try
        {
            element.SelectedIndex = arguments[1];
        }
        catch (ScreenException ex)
        {
            throw new WasmException($"app.select: {ex.Message}");
        }

        return 0;
    }

    /// <summary>checked(element): whether a switch is on, 1 or 0.</summary>
    private int GetChecked(Span<byte> memory, ReadOnlySpan<int> arguments)
    {
        ScreenElement element = Element(arguments[0], "app.checked");
        try
        {
            return element.IsChecked ? 1 : 0;
        }
        catch (ScreenException ex)
        {
            throw new WasmException($"app.checked: {ex.Message}");
        }
    }

    /// <summary>set-checked(element, state): turns a switch on, or off with 0.</summary>
    private int SetChecked(Span<byte> memory, ReadOnlySpan<int> arguments)
    {
        ScreenElement element = Element(arguments[0], "app.set-checked");
        try
        {
            element.IsChecked = arguments[1] != 0;
        }
        catch (ScreenException ex)
        {
            throw new WasmException($"app.set-checked: {ex.Message}");
        }

        return 0;
    }

    /// <summary>set-colors(element, colors, count): the colors of a grid of colors, each 0xRRGGBB.</summary>
    private int SetColors(Span<byte> memory, ReadOnlySpan<int> arguments)
    {
        ScreenElement element = Element(arguments[0], "app.set-colors");
        int[] colors = AppReader.ReadNumbers(memory, arguments[1], arguments[2], "app.set-colors");
        try
        {
            element.SetColors(colors);
        }
        catch (ScreenException ex)
        {
            throw new WasmException($"app.set-colors: {ex.Message}");
        }

        return 0;
    }

    /// <summary>on(event, length, action): runs that action of the app each time the layout raises that event.</summary>
    private int On(Span<byte> memory, ReadOnlySpan<int> arguments)
    {
        string name = AppReader.Read(memory, arguments[0], arguments[1], "app.on");
        if (!_actions.ContainsKey(name) && _actions.Count >= MaxEvents)
        {
            throw new WasmException($"app.on: an app answers {MaxEvents} events at most.");
        }

        _actions[name] = arguments[2];
        return 0;
    }

    /// <summary>every(milliseconds, action): runs that action of the app on that period, the first time one period from now.</summary>
    private int Every(Span<byte> memory, ReadOnlySpan<int> arguments)
    {
        int interval = arguments[0];
        if (interval <= 0)
        {
            throw new WasmException($"app.every: a period of {interval} ms.");
        }

        if (_timers.Count >= MaxTimers)
        {
            throw new WasmException($"app.every: an app has {MaxTimers} timers at most.");
        }

        _timers.Add(new AppTimer(arguments[1], interval));
        return 0;
    }

    /// <summary>keep(text, length): the text the system keeps for the app while it is closed.</summary>
    private int Keep(Span<byte> memory, ReadOnlySpan<int> arguments)
    {
        _kept.Text = AppReader.Read(memory, arguments[0], arguments[1], "app.keep");
        return 0;
    }

    /// <summary>kept(result): that text. Its address and its length are written at "result".</summary>
    private int GetKept(Span<byte> memory, ReadOnlySpan<int> arguments)
    {
        _writer.Require(arguments[0], 2 * sizeof(int), "app.kept");
        _writer.WriteText(arguments[0], _kept.Text, "app.kept");
        return 0;
    }

    /// <summary>log(text, length): a line in the kernel's log, after the app's name.</summary>
    private int Log(Span<byte> memory, ReadOnlySpan<int> arguments)
    {
        _log(AppReader.Read(memory, arguments[0], arguments[1], "app.log"));
        return 0;
    }

    /// <summary>buttons(element): the buttons of a GamePad that are held now, as the bits of the flags.</summary>
    private int GetButtons(Span<byte> memory, ReadOnlySpan<int> arguments)
    {
        ScreenElement element = Element(arguments[0], "app.buttons");
        return element is IGamePad pad
            ? (int)pad.HeldButtons
            : throw new WasmException($"app.buttons: {element.Kind} '{element.Id}' has no buttons.");
    }

    /// <summary>opened-file(result): the path of the file the system gave the app to open last. Its address and its length are written at "result".</summary>
    private int GetOpenedFile(Span<byte> memory, ReadOnlySpan<int> arguments)
    {
        // The place of the answer first: the allocator runs for nothing when it is outside.
        _writer.Require(arguments[0], 8, "app.opened-file");
        _writer.WriteText(arguments[0], OpenedFile, "app.opened-file");
        return 0;
    }

    /// <summary>The element the app has that number for.</summary>
    /// <param name="function">The function the app called, for the message.</param>
    /// <exception cref="WasmException">The app was never given that number.</exception>
    public ScreenElement Element(int number, string function)
    {
        if (number < 1 || number > _elements.Count)
        {
            throw new WasmException($"{function}: {number} is not an element the app found.");
        }

        return _elements[number - 1];
    }
}
