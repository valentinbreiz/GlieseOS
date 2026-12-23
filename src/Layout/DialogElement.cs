using System.Collections.Generic;
using GlieseOS.Apps;
using GlieseOS.Ui.Blocks;

namespace GlieseOS.Layout;

/// <summary>
/// A Dialog. A phone shows it as a box over the screen; the watch gives it the whole panel:
/// its title, what it says, its field when it has one, and its buttons at the end. It is a
/// column like a screen's, so a long text scrolls.
/// </summary>
internal sealed class DialogElement : WatchElement
{
    private readonly LabelBlock _text;

    /// <summary>The dialog's blocks, top to bottom.</summary>
    public List<Block> Blocks { get; } = [];

    /// <summary>The dialog's TextField, null for a dialog without one.</summary>
    public FieldBlock? Field { get; }

    /// <summary>The event raised when the button that goes on was tapped, null for none.</summary>
    public string? OnAccept { get; }

    /// <summary>How far the dialog is scrolled.</summary>
    public int Scroll { get; set; }

    /// <param name="accept">What the button that goes on says, null for a dialog that only tells.</param>
    /// <param name="cancel">What the other button says, when it is the only one.</param>
    public DialogElement(AppHost host, string title, string text, string? accept, string cancel, string? onAccept, bool hasField)
        : base(host, "Dialog")
    {
        OnAccept = onAccept;

        TitleBlock heading = new(host, false)
        {
            Title = title
        };
        Blocks.Add(heading);

        _text = new LabelBlock(host, text);
        Blocks.Add(_text);

        if (hasField)
        {
            Field = new FieldBlock(host);
            Blocks.Add(Field);
        }

        Blocks.Add(new ButtonsBlock(host, cancel, accept));
    }

    /// <summary>Sets what the dialog says under its title.</summary>
    public override void SetText(string text)
    {
        _text.SetText(text);
    }

    public override string GetText()
    {
        return _text.GetText();
    }

    public override void Show()
    {
        Host.OpenDialog(this);
    }

    public override void Hide()
    {
        if (ReferenceEquals(Host.Dialog, this))
        {
            Host.CloseDialog(false);
        }
    }
}
