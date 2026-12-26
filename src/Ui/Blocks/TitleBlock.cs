using GlieseOS.Apps;

namespace GlieseOS.Ui.Blocks;

/// <summary>
/// The top of a screen: the time, since the watch has no status bar, and under it what the
/// screen is. A dialog's has no time.
/// </summary>
internal sealed class TitleBlock : Block
{
    private const int LineGap = 2;

    private readonly FittedText _title = new(string.Empty, WatchText.Body);
    private readonly bool _showsTime;

    /// <summary>The time, as text ("09:41").</summary>
    public string Time { get; set; } = string.Empty;

    public string Title
    {
        get => _title.Text;
        set => _title.Text = value;
    }

    public TitleBlock(AppHost host, bool showsTime) : base(host, "Screen")
    {
        _showsTime = showsTime;
    }

    public override void Measure(int width)
    {
        int height = _showsTime ? WatchText.Small.LineHeight : 0;
        if (Title.Length > 0)
        {
            height += WatchText.Body.LineHeight + (_showsTime ? LineGap : 0);
        }

        Height = height;
    }

    public override void Draw(Painter painter, int top)
    {
        int y = top;
        if (_showsTime)
        {
            int timeWidth = WatchText.Measure(Time, WatchText.Small);
            WatchText.Draw(painter.Canvas, Time, WatchText.Small, Host.Lit ? WatchColors.Text : WatchColors.DimText, painter.CenterX - (timeWidth / 2), y);
            y += WatchText.Small.LineHeight + LineGap;
        }

        if (Title.Length == 0)
        {
            return;
        }

        int room = painter.WidthAt(y, WatchText.Body.LineHeight);
        int width = _title.WidthFor(room);
        WatchText.Draw(painter.Canvas, _title.For(room), WatchText.Body, Host.Lit ? WatchColors.Text : WatchColors.AccentLight, painter.CenterX - (width / 2), y);
    }
}
