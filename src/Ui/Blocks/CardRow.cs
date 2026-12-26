using System.Collections.Generic;
using GlieseOS.Apps;
using GlieseOS.Layout;

namespace GlieseOS.Ui.Blocks;

/// <summary>
/// A Row of a Card. On the watch a row is a shape of its own: its label, smaller, over its
/// value, where a phone writes them side by side; or its label beside its switch. A row of the
/// watch's own apps can have a value and a switch: a tap on the switch turns it, and one on the
/// rest of the row raises its event.
/// </summary>
internal sealed class CardRow : WatchElement
{
    private string _value;

    /// <summary>What the row is about.</summary>
    public string Label { get; }

    /// <summary>The row's switch, null for a row with a value.</summary>
    public SwitchElement? Switch { get; }

    /// <summary>The event a tap on the row raises, null for a row that only tells.</summary>
    public string? OnClick { get; }

    /// <summary>Whether the row has a switch and an event of its own.</summary>
    public bool HasBoth => Switch is not null && OnClick is not null;

    /// <summary>The label, cut to the row's width.</summary>
    public FittedText FittedLabel { get; }

    /// <summary>The lines of the label of a row with a switch, or of the value of another row.</summary>
    public List<FittedText> Lines { get; } = [];

    /// <summary>Where the row's top is in its card, and its height, which the card sets when it is measured.</summary>
    public int Top { get; set; }

    public int Height { get; set; }

    public string Value => _value;

    public CardRow(AppHost host, string label, string value, SwitchElement? control, string? onClick) : base(host, "Row")
    {
        Label = label;
        _value = value;
        Switch = control;
        OnClick = onClick;
        FittedLabel = new FittedText(label, WatchText.Small);
    }

    public override void SetText(string text)
    {
        if (text == _value)
        {
            return;
        }

        _value = text;
        Host.Touch();
    }

    public override string GetText()
    {
        return _value;
    }
}
