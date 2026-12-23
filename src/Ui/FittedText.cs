namespace GlieseOS.Ui;

/// <summary>
/// A line of text that is cut to the width it is given, which changes as its row moves on the
/// round panel: the cut is made again only when the width or the text did change.
/// </summary>
internal sealed class FittedText
{
    private readonly TextStyle _style;

    private string _text;
    private int _fullWidth = -1;

    /// <summary>The width the text was last cut to, with what it gave and how wide that is.</summary>
    private int _room = -1;
    private string _fitted = string.Empty;
    private int _fittedWidth;

    public string Text
    {
        get => _text;
        set
        {
            if (value == _text)
            {
                return;
            }

            _text = value;
            _fullWidth = -1;
            _room = -1;
        }
    }

    /// <summary>The width of the whole text.</summary>
    public int FullWidth
    {
        get
        {
            if (_fullWidth < 0)
            {
                _fullWidth = WatchText.Measure(_text, _style);
            }

            return _fullWidth;
        }
    }

    public FittedText(string text, TextStyle style)
    {
        _text = text;
        _style = style;
    }

    /// <summary>The text as it fits in that width.</summary>
    public string For(int room)
    {
        if (FullWidth <= room)
        {
            return _text;
        }

        Cut(room);
        return _fitted;
    }

    /// <summary>How wide the text is once it fits in that width.</summary>
    public int WidthFor(int room)
    {
        if (FullWidth <= room)
        {
            return FullWidth;
        }

        Cut(room);
        return _fittedWidth;
    }

    private void Cut(int room)
    {
        if (room == _room)
        {
            return;
        }

        _room = room;
        _fitted = WatchText.Fit(_text, _style, room);
        _fittedWidth = WatchText.Measure(_fitted, _style);
    }
}
