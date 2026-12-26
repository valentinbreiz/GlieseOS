using System;
using System.Collections.Generic;
using GlieseOS.Apps;
using GlieseOS.Runtime.Apps;
using GlieseOS.Runtime.Apps.Interfaces;

namespace GlieseOS.Ui.Blocks;

/// <summary>
/// A TextArea: a text of many lines, which the column scrolls with the rest. The watch has no
/// keyboard, so the text is read here and not changed.
/// </summary>
internal sealed class TextAreaBlock : Block
{
    /// <summary>The most lines that are shown of a text.</summary>
    private const int MaxLines = 2000;

    /// <summary>A line is no wider than this: it sits away from the round edge.</summary>
    private const int MaxLineWidth = 312;

    private const string EmptyText = "No text. The watch has no keyboard to write one with.";

    private readonly List<FittedText> _lines = [];

    private string _text = string.Empty;

    /// <summary>The width the lines were made for, 0 once the text changed.</summary>
    private int _linesWidth;

    /// <summary>The text came from a file whose lines end with a carriage return and a line feed.</summary>
    private bool _windowsLines;

    public override int MaxTextBytes => StorageInterface.MaxTextBytes;

    public override string FileText
    {
        get => _windowsLines ? LineEnds.ToWindowsLines(_text) : _text;
        set
        {
            bool windowsLines = LineEnds.HasWindowsLines(value);
            SetText(windowsLines ? LineEnds.ToLineFeeds(value) : value);
            _windowsLines = windowsLines;
        }
    }

    public TextAreaBlock(AppHost host) : base(host, "TextArea")
    {
    }

    public override void SetText(string text)
    {
        _windowsLines = false;
        if (text == _text)
        {
            return;
        }

        _text = text;
        _linesWidth = 0;
        Host.Touch();
    }

    public override string GetText()
    {
        return _text;
    }

    public override void Measure(int width)
    {
        int lineWidth = Math.Min(width, MaxLineWidth);
        if (lineWidth != _linesWidth)
        {
            _linesWidth = lineWidth;
            _lines.Clear();
            List<string> lines = WatchText.Wrap(_text.Length == 0 ? EmptyText : _text, WatchText.Small, lineWidth, MaxLines);
            for (int i = 0; i < lines.Count; i++)
            {
                _lines.Add(new FittedText(lines[i], WatchText.Small));
            }
        }

        Height = _lines.Count * WatchText.Small.LineHeight;
    }

    public override void Draw(Painter painter, int top)
    {
        int height = WatchText.Small.LineHeight;
        int first = Math.Max(0, -top / height);
        for (int i = first; i < _lines.Count; i++)
        {
            int y = top + (i * height);
            if (y >= painter.Size)
            {
                break;
            }

            int room = Math.Min(painter.WidthAt(y, height), MaxLineWidth);
            WatchText.Draw(painter.Canvas, _lines[i].For(room), WatchText.Small, _text.Length == 0 ? WatchColors.DimText : WatchColors.Text, painter.CenterX - (room / 2), y);
        }
    }
}
