using System;
using System.Collections.Generic;
using GlieseOS.Apps;
using GlieseOS.Ui.Blocks;

namespace GlieseOS.Layout;

/// <summary>
/// An element of an app's layout as the app's code sees it: found by its id, changed through
/// its properties. It has what PegasiOS's own (Apps/AppElement.cs, apps/sdk/Element.cs) has,
/// under the same names, so that the code of an app says the same thing to a phone and to a
/// watch. Each kind of element has the properties that make sense for it: another one throws.
/// </summary>
internal abstract class WatchElement
{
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
    /// What a field holds when it is an address, a time or a date. The watch then has keys for
    /// it under the field, where a phone has its keyboard. PegasiOS's elements have no such
    /// property.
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
    public virtual void SetRows(List<ListRow> rows)
    {
        throw Missing("rows");
    }

    /// <summary>Gives a grid of colors its colors, each 0xRRGGBB.</summary>
    public virtual void SetColors(List<int> colors)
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
        return new InvalidOperationException($"A {Kind} has no {what}.");
    }
}
