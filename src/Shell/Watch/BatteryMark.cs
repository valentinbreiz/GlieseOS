using System.Drawing;
using Aura.UI.Components;
using Aura.UI.Drawing;
using Aura.UI.Touch;
using Cosmos.Kernel.System.Graphics.Fonts;
using GlieseOS.Hardware;

namespace GlieseOS.Shell.Watch;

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

    /// <summary>The percentage the text says, -1 before the first one.</summary>
    private int _percent = -1;
    private bool _bolt;

    public BatteryMark() : base(0, 0, MarkWidth, MarkHeight)
    {
    }

    /// <summary>
    /// Shows another battery, when it reads differently. The face calls it at each pass of the
    /// kernel's loop, so the text is made only once the percentage is another one: made each time,
    /// it filled 13 MB of the watch's memory a second.
    /// </summary>
    /// <returns>True when it does.</returns>
    public bool Show(BatteryStatus battery)
    {
        if (battery.Percent == _percent && battery.IsPluggedIn == _bolt)
        {
            return false;
        }

        _percent = battery.Percent;
        _text = battery.PercentText;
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
        Font font = Theme.Style.Small;
        int before = _bolt ? BoltWidth + BoltGap : 0;
        int left = (Width - before - font.MeasureString(_text)) / 2;
        if (_bolt)
        {
            SoftShapes.FillBolt(GetBuffer(), left, (Height - BoltHeight) / 2, BoltWidth, BoltHeight, Theme.Colors.Text);
        }

        TextDrawing.DrawString(GetBuffer(), _text, font, Theme.Colors.Text, left + before, (Height - font.Height) / 2);
    }
}
