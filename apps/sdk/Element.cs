// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System.Collections.Generic;

namespace GlieseOS.Sdk;

/// <summary>
/// An element of the app's layout, which <see cref="App.Find" /> gives. Asking an element for
/// what it does not have (the rows of a Label) stops the app.
/// </summary>
public readonly struct Element
{
    /// <summary>What the system takes as the index of a row to mean every row.</summary>
    private const int EveryRow = -1;

    private readonly uint _number;

    /// <summary>The number the system knows the element by, for a function of another interface that takes an element.</summary>
    internal uint Number => _number;

    /// <summary>
    /// The row selected in a ListBox, the one last tapped in a Card, or the color chosen in a
    /// Swatches, from 0, or -1 for none.
    /// Setting it raises no event.
    /// </summary>
    public int SelectedIndex
    {
        get => AppImports.SelectedIndex(_number);
        set => AppImports.Select(_number, value);
    }

    /// <summary>Whether a Switch is on. Setting it raises no event.</summary>
    public bool Checked
    {
        get => AppImports.Checked(_number);
        set => AppImports.SetChecked(_number, value);
    }

    /// <summary>The buttons of a GamePad that are held now, by a finger or by a key.</summary>
    public PadButtons Buttons => AppImports.Buttons(_number);

    /// <summary>
    /// Whether a ListBox is marking: each row then has a box, and a tap marks the row or
    /// clears its mark where it would select the row. A list that starts or stops marking has
    /// no mark.
    /// </summary>
    public bool Marking
    {
        set => AppImports.SetMarking(_number, value);
    }

    /// <summary>Whether a Command can be tapped. One that cannot is dimmed.</summary>
    public bool Enabled
    {
        set => AppImports.SetEnabled(_number, value);
    }

    internal Element(uint number)
    {
        _number = number;
    }

    /// <summary>
    /// Sets what a Label, a Button or a Command says, the value on the right of a Row, the
    /// text a TextField or a TextArea holds, what a Dialog says under its title, what a ListBox
    /// says while it has no row, or the title the screen has while a Page is shown. A text is
    /// 4096 bytes of UTF-8 at most, and 64 KiB for a TextArea, which then has its caret at its
    /// start.
    /// </summary>
    public void SetText(string text)
    {
        AppImports.SetText(_number, text);
    }

    /// <summary>What <see cref="SetText" /> sets, as it is now: in a TextField or a TextArea, what was typed.</summary>
    public string GetText()
    {
        return AppImports.Text(_number);
    }

    /// <summary>Sets what a TextField shows while it is empty.</summary>
    public void SetHint(string text)
    {
        AppImports.SetHint(_number, text);
    }

    /// <summary>
    /// Says what a TextField holds: a watch, which has no keyboard, gives an address keys of its
    /// own, and has the numbers of a time, of a date or of a length of time picked, starting on
    /// the field's text or else on its hint. A phone has its keyboard for all of them.
    /// </summary>
    public void SetKeys(FieldKeys keys)
    {
        AppImports.SetKeys(_number, keys);
    }

    /// <summary>
    /// Sets the rows of a ListBox, each one line. In a row, a tab separates the title, on the
    /// left, from the detail, on the right. It clears the selection and the marks.
    /// </summary>
    public void SetItems(List<string> items)
    {
        AppImports.SetItems(_number, items.ToArray());
    }

    /// <summary>
    /// Sets the rows of a ListBox, 1024 at most, each with what a <see cref="ListRow" /> has:
    /// a picture, a title, a note under it, a detail on the right. It clears the selection and
    /// the marks. The list stays where it was scrolled to, as far as the new rows go.
    /// </summary>
    public void SetRows(List<ListRow> rows)
    {
        AppImports.SetRows(_number, rows.ToArray());
    }

    /// <summary>
    /// Adds rows after the ones a ListBox has. Its selection, its marks and the place it is
    /// scrolled to stay. With the list's onEnd event, which says the list is near its last
    /// row, it fills a long list as it is read, a part in each call.
    /// </summary>
    public void AddRows(List<ListRow> rows)
    {
        AppImports.AddRows(_number, rows.ToArray());
    }

    /// <summary>
    /// Sets the colors of a Swatches, each its red, green and blue, a byte each: 0xRRGGBB. It
    /// chooses none. More colors than the Swatches has room for (its rows, five colors a row)
    /// stops the app.
    /// </summary>
    public void SetColors(List<int> colors)
    {
        uint[] values = new uint[colors.Count];
        for (int i = 0; i < values.Length; i++)
        {
            values[i] = (uint)colors[i];
        }

        AppImports.SetColors(_number, values);
    }

    /// <summary>
    /// Sets the rows of a Card, 64 at most, in place of the ones it has: a title, a value and,
    /// when the row has one, a switch.
    /// </summary>
    /// <param name="tapped">The event a tap on a row raises, empty for none: <see cref="SelectedIndex" /> is then the row.</param>
    /// <param name="turned">The event a tap on the switch of a row raises, empty for none.</param>
    public void SetCardRows(List<CardRow> rows, string tapped, string turned)
    {
        AppImports.SetCardRows(_number, rows.ToArray(), tapped, turned);
    }

    /// <summary>On a watch, shows a Page from its top, however far it was scrolled.</summary>
    public void ScrollToTop()
    {
        AppImports.ScrollToTop(_number);
    }

    /// <summary>Scrolls a ListBox no further than it takes to show a row whole.</summary>
    public void ShowRow(int index)
    {
        AppImports.ShowRow(_number, index);
    }

    /// <summary>Marks a row of a ListBox that is marking, or clears its mark. It raises no event.</summary>
    public void SetMark(int index, bool marked)
    {
        AppImports.SetMark(_number, index, marked);
    }

    /// <summary>Marks every row of a ListBox that is marking, or clears every mark. It raises no event.</summary>
    public void SetAllMarks(bool marked)
    {
        AppImports.SetMark(_number, EveryRow, marked);
    }

    /// <summary>The rows of a ListBox that are marked, from 0, in order.</summary>
    public int[] GetMarks()
    {
        return AppImports.Marks(_number);
    }

    /// <summary>
    /// Shows a CommandBar, shows a Page in place of the one that is shown, or opens a Dialog
    /// over the screen, in place of the one that is open. It raises no event.
    /// </summary>
    public void Show()
    {
        AppImports.Show(_number);
    }

    /// <summary>
    /// Hides a CommandBar, whose place the other elements take, or closes a Dialog. It raises
    /// no event. A Page is not hidden: showing another takes its place.
    /// </summary>
    public void Hide()
    {
        AppImports.Hide(_number);
    }

    /// <summary>
    /// Runs frames of the cartridge of a Wasm4, six at most, with those buttons held on its
    /// gamepad, and shows the screen the last one left. A cartridge is written for 60 frames
    /// a second. One that stops, or takes too long over a frame, stops the app. The package
    /// asks for it with &lt;Uses interface="wasm4" /&gt;.
    /// </summary>
    public void RunFrames(int frames, Wasm4Buttons buttons)
    {
        Wasm4Imports.Run(_number, (uint)frames, buttons);
    }
}
