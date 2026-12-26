using System;
using System.Collections.Generic;
using GlieseOS.Apps;
using GlieseOS.Runtime.Apps;
using GlieseOS.Runtime.Apps.Abi;
using GlieseOS.Ui.Blocks;

namespace GlieseOS.Layout;

/// <summary>
/// An element of an app's layout as the app's code sees it: found by its id, changed through
/// its properties, whether that code is a module of a package (Runtime/Apps/WasmApp.cs) or a
/// class of the watch (<see cref="IWatchApp"/>). It has what PegasiOS's own (apps/sdk/Element.cs)
/// has. Each kind of element has the properties that make sense for it: another one throws an
/// <see cref="AppException"/>, which stops a module.
/// </summary>
internal abstract class WatchElement
{
    /// <summary>The progress of a button that shows none.</summary>
    public const int NoProgress = -1;

    /// <summary>The app whose layout the element is of.</summary>
    public AppHost Host { get; }

    /// <summary>The element's name in a layout file ("Label"), for a message.</summary>
    public string Kind { get; }

    /// <summary>The row selected in a list, or the color chosen in a grid of colors, from 0, or -1 for none.</summary>
    public virtual int SelectedIndex
    {
        get => throw Missing("selectedIndex");
        set => throw Missing("selectedIndex");
    }

    /// <summary>Whether a switch is on. Setting it raises no event.</summary>
    public virtual bool Checked
    {
        get => throw Missing("checked state");
        set => throw Missing("checked state");
    }

    /// <summary>Whether a list is marking: a tap then marks a row where it would open it.</summary>
    public virtual bool Marking
    {
        get => throw Missing("marking state");
        set => throw Missing("marking state");
    }

    /// <summary>Whether a command can be used now.</summary>
    public virtual bool Enabled
    {
        get => throw Missing("enabled state");
        set => throw Missing("enabled state");
    }

    /// <summary>
    /// What a field holds when it is an address, a time, a date or a length of time. The watch
    /// then has keys for it under the field, where a phone has its keyboard. PegasiOS's elements
    /// have no such property.
    /// </summary>
    public virtual FieldKeys Keys
    {
        get => throw Missing("keys");
        set => throw Missing("keys");
    }

    /// <summary>What a field shows, dimmed, while it holds nothing. PegasiOS's elements have no such property.</summary>
    public virtual string Hint
    {
        get => throw Missing("hint");
        set => throw Missing("hint");
    }

    /// <summary>The longest text <see cref="SetText"/> takes of a module, in bytes of UTF-8.</summary>
    public virtual int MaxTextBytes => AppReader.MaxLength;

    /// <summary>The text of a text area as a file holds it, which the storage reads and writes without the text passing through the app.</summary>
    public virtual string FileText
    {
        get => throw Missing("text of a file");
        set => throw Missing("text of a file");
    }

    protected WatchElement(AppHost host, string kind)
    {
        Host = host;
        Kind = kind;
    }

    /// <summary>
    /// Sets what a label or a command says, the value of a row, what a field holds, what a
    /// dialog says under its title, or what a list says while it has no row.
    /// </summary>
    public virtual void SetText(string text)
    {
        throw Missing("text");
    }

    /// <summary>What <see cref="SetText"/> sets, as it is now.</summary>
    public virtual string GetText()
    {
        throw Missing("text");
    }

    /// <summary>Gives a list its rows.</summary>
    public virtual void SetRows(IReadOnlyList<ListRow> rows)
    {
        throw Missing("rows");
    }

    /// <summary>Gives a list rows after the ones it has.</summary>
    public virtual void AddRows(IReadOnlyList<ListRow> rows)
    {
        throw Missing("rows");
    }

    /// <summary>Gives a list its rows as texts: in each, a tab separates the title from the detail.</summary>
    public virtual void SetItems(IReadOnlyList<string> items)
    {
        throw Missing("items");
    }

    /// <summary>
    /// Shows on a button how far what it started is, in hundredths: it takes no tap meanwhile.
    /// <see cref="NoProgress"/> gives the button back.
    /// </summary>
    public virtual void SetProgress(int hundredths)
    {
        throw Missing("progress");
    }

    /// <summary>Gives a grid of colors its colors, each 0xRRGGBB.</summary>
    public virtual void SetColors(IReadOnlyList<int> colors)
    {
        throw Missing("colors");
    }

    /// <summary>Brings a row of a list in sight.</summary>
    public virtual void ShowRow(int index)
    {
        throw Missing("rows");
    }

    /// <summary>Marks a row of a list, or takes its mark away.</summary>
    public virtual void SetMark(int index, bool marked)
    {
        throw Missing("marks");
    }

    /// <summary>Marks every row of a list, or none.</summary>
    public virtual void SetAllMarks(bool marked)
    {
        throw Missing("marks");
    }

    /// <summary>The rows of a list that are marked, in order.</summary>
    public virtual int[] GetMarks()
    {
        throw Missing("marks");
    }

    /// <summary>Shows a page in place of the one shown, opens a dialog, or shows an element that was hidden.</summary>
    public virtual void Show()
    {
        throw Missing("way to be shown");
    }

    /// <summary>Hides an element of the screen, or closes a dialog.</summary>
    public virtual void Hide()
    {
        throw Missing("way to be hidden");
    }

    protected Exception Missing(string what)
    {
        return new AppException($"A {Kind} has no {what}.");
    }
}
