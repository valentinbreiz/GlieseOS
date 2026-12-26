using System;
using System.Drawing;
using GlieseOS.Apps;

namespace GlieseOS.Ui.Blocks;

/// <summary>
/// A Button, in the middle of the column, or in its share of a row of them
/// (<see cref="ButtonRowBlock"/>). While what it started goes on (an install), it fills from its
/// left as far as that is, and takes no tap. A quiet one is not in the accent.
/// </summary>
internal sealed class ButtonBlock : Block
{
    public const int ButtonHeight = 64;

    private const int MinButtonWidth = 200;
    private const int TextPadding = 28;

    /// <summary>The least space on each side of the word of a button that shares its row.</summary>
    private const int SharedPadding = 14;
    private const int Whole = 100;

    private readonly FittedText _text;
    private readonly string? _onClick;
    private readonly bool _quiet;
    private int _progress = NoProgress;

    /// <summary>Whether a tap does something: nothing that it started goes on.</summary>
    public bool TakesTap => _progress == NoProgress;

    /// <summary>The least width the button has in a row of them.</summary>
    public int SharedWidth => _text.FullWidth + (SharedPadding * 2);

    public override int GapAbove => 16;

    public ButtonBlock(AppHost host, string text, string? onClick, bool quiet) : base(host, "Button")
    {
        _quiet = quiet;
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
        DrawAt(painter, painter.CenterX - (width / 2), top, width, TextPadding);
    }

    /// <summary>Draws the button in its share of a row.</summary>
    public void DrawShared(Painter painter, int x, int top, int width)
    {
        DrawAt(painter, x, top, width, SharedPadding);
    }

    private void DrawAt(Painter painter, int x, int top, int width, int padding)
    {
        bool pressed = PressedItem != NoItem;
        if (_progress == NoProgress)
        {
            Color fill = _quiet ? (pressed ? WatchColors.SurfacePressed : WatchColors.Surface) : pressed ? WatchColors.AccentLight : WatchColors.Accent;
            Paint.FillRounded(painter.Canvas, x, top, width, ButtonHeight, ButtonHeight / 2, fill);
        }
        else
        {
            // Never narrower than its two round ends.
            int filled = Math.Max(ButtonHeight, width * _progress / Whole);
            Paint.FillRounded(painter.Canvas, x, top, width, ButtonHeight, ButtonHeight / 2, WatchColors.Surface);
            Paint.FillRounded(painter.Canvas, x, top, filled, ButtonHeight, ButtonHeight / 2, WatchColors.Accent);
        }

        int room = width - (padding * 2);
        int textLeft = x + ((width - _text.WidthFor(room)) / 2);
        WatchText.Draw(painter.Canvas, _text.For(room), WatchText.Body, WatchColors.Text, textLeft, top + ((ButtonHeight - WatchText.Body.LineHeight) / 2));
    }

    public override int ItemAt(Painter painter, int top, int x, int y)
    {
        int half = WidthOn(painter, top) / 2;
        bool inside = y >= top && y < top + ButtonHeight && x >= painter.CenterX - half && x < painter.CenterX + half;
        return inside && TakesTap ? 0 : NoItem;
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
