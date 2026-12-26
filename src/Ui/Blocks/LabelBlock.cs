using System;
using System.Collections.Generic;
using System.Drawing;
using GlieseOS.Apps;

namespace GlieseOS.Ui.Blocks;

/// <summary>
/// A text of the screen, in the middle of the column: on two lines at most, or as many as it
/// takes when the layout lets it wrap. A text that says less (color="dim") is written smaller,
/// and a time that is looked at (size="large") larger, on one line.
/// </summary>
internal sealed class LabelBlock : Block
{
    /// <summary>The most lines a text takes, and the most when the layout does not let it wrap.</summary>
    private const int MaxLines = 12;
    private const int MaxUnwrappedLines = 2;

    /// <summary>A text is no wider than this, less than a row: its lines sit away from the round edge.</summary>
    private const int MaxTextWidth = 312;

    private readonly List<FittedText> _lines = [];
    private readonly TextStyle _style;
    private readonly Color _color;
    private readonly bool _wraps;

    private string _text;

    public LabelBlock(AppHost host, string text, bool dim, bool large, bool wraps) : base(host, "Label")
    {
        _text = text;
        _style = large ? WatchText.Large : dim ? WatchText.Small : WatchText.Body;
        _color = dim ? WatchColors.DimText : WatchColors.Text;
        _wraps = wraps;
    }

    /// <summary>A text of a dialog: small, in the color of text, on as many lines as it takes.</summary>
    public LabelBlock(AppHost host, string text) : base(host, "Dialog")
    {
        _text = text;
        _style = WatchText.Small;
        _color = WatchColors.Text;
        _wraps = true;
    }

    public override void SetText(string text)
    {
        if (text == _text)
        {
            return;
        }

        _text = text;
        Host.Touch();
    }

    public override string GetText()
    {
        return _text;
    }

    public override void Measure(int width)
    {
        _lines.Clear();
        if (_text.Length > 0 && _style == WatchText.Large)
        {
            _lines.Add(new FittedText(_text, _style));
        }
        else if (_text.Length > 0)
        {
            // A text the layout keeps on one line has a second one on the watch: the panel is
            // half as wide as a phone's, and what ends a text is often what it is about (the
            // folder shown, at the end of its path).
            int maxLines = _wraps || _text.Contains('\n') ? MaxLines : MaxUnwrappedLines;
            List<string> lines = WatchText.Wrap(_text, _style, Math.Min(width, MaxTextWidth), maxLines);
            for (int i = 0; i < lines.Count; i++)
            {
                _lines.Add(new FittedText(lines[i], _style));
            }
        }

        Height = _lines.Count * _style.LineHeight;
    }

    public override void Draw(Painter painter, int top)
    {
        for (int i = 0; i < _lines.Count; i++)
        {
            int y = top + (i * _style.LineHeight);
            if (y + _style.LineHeight <= 0 || y >= painter.Size)
            {
                continue;
            }

            FittedText line = _lines[i];
            int room = _style == WatchText.Large ? painter.MaxWidth : Math.Min(painter.WidthAt(y, _style.LineHeight), MaxTextWidth);
            int width = line.WidthFor(room);
            WatchText.Draw(painter.Canvas, line.For(room), _style, Host.Lit ? WatchColors.Text : _color, painter.CenterX - (width / 2), y);
        }
    }
}
