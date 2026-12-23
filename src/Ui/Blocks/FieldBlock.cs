using System;
using GlieseOS.Apps;

namespace GlieseOS.Ui.Blocks;

/// <summary>
/// The TextField of a dialog: what it holds, and a caret after it. The watch has no keyboard
/// yet, so nothing types in it: it shows what the app's code gave it.
/// </summary>
internal sealed class FieldBlock : Block
{
    private const int FieldHeight = 60;
    private const int MaxFieldWidth = 300;
    private const int Radius = 18;
    private const int Border = 2;
    private const int Padding = 18;
    private const int CaretWidth = 3;
    private const int CaretGap = 3;

    private readonly FittedText _text = new(string.Empty, WatchText.Body);

    public FieldBlock(AppHost host) : base(host, "TextField")
    {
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

    public override void Measure(int width)
    {
        Height = FieldHeight;
    }

    public override void Draw(Painter painter, int top)
    {
        int width = Math.Min(painter.WidthAt(top, FieldHeight), MaxFieldWidth);
        int x = painter.CenterX - (width / 2);

        // An outline in the accent: the field is the one the keys would go to.
        Paint.FillRounded(painter.Canvas, x, top, width, FieldHeight, Radius, WatchColors.Accent);
        Paint.FillRounded(painter.Canvas, x + Border, top + Border, width - (Border * 2), FieldHeight - (Border * 2), Radius - Border, WatchColors.Surface);

        int room = width - (Padding * 2) - CaretGap - CaretWidth;
        int textTop = top + ((FieldHeight - WatchText.Body.LineHeight) / 2);
        WatchText.Draw(painter.Canvas, _text.For(room), WatchText.Body, WatchColors.Text, x + Padding, textTop);
        painter.Canvas.DrawFilledRectangle(WatchColors.AccentLight, x + Padding + _text.WidthFor(room) + CaretGap, textTop + 2, CaretWidth, WatchText.Body.LineHeight - 4);
    }
}
