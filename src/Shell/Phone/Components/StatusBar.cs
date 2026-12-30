// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using Aura.UI;
using Aura.UI.Components;
using Aura.UI.Touch;

namespace GlieseOS.Shell.Phone.Components;

/// <summary>The bar at the top of the screen: the time on the left, the system's name on the right.</summary>
internal sealed class StatusBar : Container
{
    public const int BarHeight = 56;

    private const int Padding = 24;
    private const string SystemName = "GlieseOS";

    private readonly Label _time;

    /// <summary>The time shown, as text ("09:41").</summary>
    public string Time
    {
        get => _time.Text;
        set => _time.Text = value;
    }

    public StatusBar(int width) : base(0, 0, width, BarHeight, Theme.GetFrame("window.bar"))
    {
        int textY = (BarHeight - Gui.Font.Height) / 2;
        _time = new Label(string.Empty, room: width)
        {
            X = Padding,
            Y = textY
        };
        AddChild(_time);

        Label name = new(SystemName, LabelKind.Dim, room: width)
        {
            Y = textY
        };
        name.X = width - Padding - name.Width;
        AddChild(name);
    }
}
