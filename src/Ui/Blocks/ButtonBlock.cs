using System;
using System.Drawing;
using GlieseOS.Apps;

namespace GlieseOS.Ui.Blocks;

/// <summary>
/// A Button, in the middle of the column. While what it started goes on (an install), it fills
/// from its left as far as that is, and takes no tap.
/// </summary>
internal sealed class ButtonBlock : Block
{
    private const int ButtonHeight = 64;
    private const int MinButtonWidth = 200;
    private const int TextPadding = 28;
    private const int Whole = 100;

    private readonly FittedText _text;
    private readonly string? _onClick;
    private int _progress = NoProgress;

    public override int GapAbove => 16;

    public ButtonBlock(AppHost host, string text, string? onClick) : base(host, "Button")
    {
        _text = new FittedText(text, WatchText.Body);
        _onClick = onClick;
    }

    public override void SetText(string text)
    {
        if (text == _text.Text)
        {
            return;
        }

        _text.Text = text;
        Host.Touch();
    }

    public override string GetText()
    {
        return _text.Text;
    }

    public override void SetProgress(int hundredths)
    {
        int progress = hundredths < 0 ? NoProgress : Math.Min(hundredths, Whole);
        if (progress == _progress)
        {
            return;
        }

        _progress = progress;
        Host.Touch();
    }

    public override void Measure(int width)
    {
        Height = ButtonHeight;
    }

    public override void Draw(Painter painter, int top)
    {
        int width = WidthOn(painter, top);
        int x = painter.CenterX - (width / 2);
        if (_progress == NoProgress)
        {
            Color fill = PressedItem == NoItem ? WatchColors.Accent : WatchColors.AccentLight;
            Paint.FillRounded(painter.Canvas, x, top, width, ButtonHeight, ButtonHeight / 2, fill);
        }
        else
        {
            // Never narrower than its two round ends.
            int filled = Math.Max(ButtonHeight, width * _progress / Whole);
            Paint.FillRounded(painter.Canvas, x, top, width, ButtonHeight, ButtonHeight / 2, WatchColors.Surface);
            Paint.FillRounded(painter.Canvas, x, top, filled, ButtonHeight, ButtonHeight / 2, WatchColors.Accent);
        }

        int room = width - (TextPadding * 2);
        int textLeft = painter.CenterX - (_text.WidthFor(room) / 2);
        WatchText.Draw(painter.Canvas, _text.For(room), WatchText.Body, WatchColors.Text, textLeft, top + ((ButtonHeight - WatchText.Body.LineHeight) / 2));
    }

    public override int ItemAt(Painter painter, int top, int x, int y)
    {
        int half = WidthOn(painter, top) / 2;
        bool inside = y >= top && y < top + ButtonHeight && x >= painter.CenterX - half && x < painter.CenterX + half;
        return inside && _progress == NoProgress ? 0 : NoItem;
    }

    public override void Tap(int item)
    {
        Host.Raise(_onClick);
    }

    private int WidthOn(Painter painter, int top)
    {
        return Math.Min(painter.WidthAt(top, ButtonHeight), Math.Max(MinButtonWidth, _text.FullWidth + (TextPadding * 2)));
    }
}
