using Aura.UI.Skin;
using GlieseOS.Apps;
using GlieseOS.Ui;

namespace GlieseOS.Layout;

/// <summary>A Command of a CommandBar: a picture of the skin, a word, and the event a tap raises.</summary>
internal sealed class CommandElement : WatchElement
{
    private bool _enabled = true;

    /// <summary>The command's picture, null when the layout names none.</summary>
    public Frame? Glyph { get; }

    /// <summary>The word under the picture.</summary>
    public FittedText Label { get; }

    public string? OnClick { get; }

    public override bool Enabled
    {
        get => _enabled;
        set
        {
            if (value == _enabled)
            {
                return;
            }

            _enabled = value;
            Host.Touch();
        }
    }

    public CommandElement(AppHost host, Frame? glyph, string text, string? onClick) : base(host, "Command")
    {
        Glyph = glyph;
        Label = new FittedText(text, WatchText.Small);
        OnClick = onClick;
    }

    public override void SetText(string text)
    {
        if (text == Label.Text)
        {
            return;
        }

        Label.Text = text;
        Host.Touch();
    }

    public override string GetText()
    {
        return Label.Text;
    }
}
