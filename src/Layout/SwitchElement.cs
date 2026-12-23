using GlieseOS.Apps;

namespace GlieseOS.Layout;

/// <summary>A Switch of a Row: on or off, turned by a tap on its row.</summary>
internal sealed class SwitchElement : WatchElement
{
    private bool _checked;

    /// <summary>The event raised when a tap turned the switch, null for none.</summary>
    public string? OnChange { get; }

    public override bool Checked
    {
        get => _checked;
        set
        {
            if (value == _checked)
            {
                return;
            }

            _checked = value;
            Host.Touch();
        }
    }

    public SwitchElement(AppHost host, bool isChecked, string? onChange) : base(host, "Switch")
    {
        _checked = isChecked;
        OnChange = onChange;
    }
}
