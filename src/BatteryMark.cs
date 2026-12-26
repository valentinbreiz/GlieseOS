using System.Drawing;
using Aura.UI.Components;
using GlieseOS.Ui;

namespace GlieseOS;

/// <summary>How full the battery is, small on the face: a percentage, with a bolt before it while the watch is on its charger.</summary>
internal sealed class BatteryMark : Component
{
    /// <summary>The mark's size: it holds "100%" and the bolt, in its middle.</summary>
    private const int MarkWidth = 140;
    private const int MarkHeight = 30;

    private const int BoltWidth = 14;
    private const int BoltHeight = 22;
    private const int BoltGap = 6;

    private string _text = string.Empty;
    private bool _bolt;

    public BatteryMark() : base(0, 0, MarkWidth, MarkHeight)
    {
    }

    /// <summary>Shows another battery, when it reads differently.</summary>
    /// <returns>True when it does.</returns>
    public bool Show(WatchBatteryStatus battery)
    {
        string text = battery.PercentText;
        if (text == _text && battery.IsPluggedIn == _bolt)
        {
            return false;
        }

        _text = text;
        _bolt = battery.IsPluggedIn;
        MarkDirty();
        return true;
    }

    /// <summary>The mark looks the same under the pointer.</summary>
    public override void Update()
    {
    }

    public override void Draw()
    {
        Clear(Color.Transparent);
        int before = _bolt ? BoltWidth + BoltGap : 0;
        int left = (Width - before - WatchText.Measure(_text, WatchText.Small)) / 2;
        if (_bolt)
        {
            Shapes.FillBolt(GetBuffer(), left, (Height - BoltHeight) / 2, BoltWidth, BoltHeight, WatchColors.Text);
        }

        WatchText.Draw(GetBuffer(), _text, WatchText.Small, WatchColors.Text, left + before, (Height - WatchText.Small.LineHeight) / 2);
    }
}
