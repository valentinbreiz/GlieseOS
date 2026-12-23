namespace GlieseOS.Ui;

/// <summary>A size the watch writes text in: its glyphs, the height of its lines and where their baseline is.</summary>
internal sealed class TextStyle
{
    /// <summary>The size the glyphs are drawn at, in pixels from the font's ascent to its descent.</summary>
    public int SizePx { get; }

    /// <summary>The height of a line.</summary>
    public int LineHeight { get; }

    /// <summary>How far below the top of a line its baseline is.</summary>
    public int Baseline { get; }

    /// <summary>The font's ascent at this size, which <see cref="WatchText.Use"/> reads once.</summary>
    public int Ascent { get; set; }

    public TextStyle(int sizePx, int lineHeight, int baseline)
    {
        SizePx = sizePx;
        LineHeight = lineHeight;
        Baseline = baseline;
        Ascent = baseline;
    }
}
