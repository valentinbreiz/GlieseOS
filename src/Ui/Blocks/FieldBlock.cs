using System;
using GlieseOS.Apps;

namespace GlieseOS.Ui.Blocks;

/// <summary>
/// The TextField of a dialog: what it holds, and a caret after it. The watch has no keyboard:
/// a field shows what the app's code gave it, and one that holds an address has keys of its
/// own under it (<see cref="Digits"/>).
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
    private const int KeysGap = 8;

    /// <summary>The longest text the keys make: four numbers of three digits, and three dots.</summary>
    private const int MaxDigits = 15;

    private readonly FittedText _text = new(string.Empty, WatchText.Body);

    /// <summary>The same, smaller: an address too wide for the field is written so, where another text is cut.</summary>
    private readonly FittedText _smallText = new(string.Empty, WatchText.Small);

    private bool _digits;

    public override bool Digits
    {
        get => _digits;
        set
        {
            _digits = value;
            Host.Touch();
        }
    }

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
        _smallText.Text = text;
        Host.Touch();
    }

    public override string GetText()
    {
        return _text.Text;
    }

    public override void Measure(int width)
    {
        Height = _digits ? FieldHeight + KeysGap + Keypad.Height : FieldHeight;
    }

    public override void Draw(Painter painter, int top)
    {
        int width = Math.Min(painter.WidthAt(top, FieldHeight), MaxFieldWidth);
        int x = painter.CenterX - (width / 2);

        // An outline in the accent: the field is the one the keys would go to.
        Paint.FillRounded(painter.Canvas, x, top, width, FieldHeight, Radius, WatchColors.Accent);
        Paint.FillRounded(painter.Canvas, x + Border, top + Border, width - (Border * 2), FieldHeight - (Border * 2), Radius - Border, WatchColors.Surface);

        int room = width - (Padding * 2) - CaretGap - CaretWidth;
        bool small = _digits && _text.FullWidth > room;
        FittedText text = small ? _smallText : _text;
        TextStyle style = small ? WatchText.Small : WatchText.Body;
        int textTop = top + ((FieldHeight - style.LineHeight) / 2);
        WatchText.Draw(painter.Canvas, text.For(room), style, WatchColors.Text, x + Padding, textTop);
        painter.Canvas.DrawFilledRectangle(WatchColors.AccentLight, x + Padding + text.WidthFor(room) + CaretGap, textTop + 2, CaretWidth, style.LineHeight - 4);

        if (_digits)
        {
            Keypad.Draw(painter, top + FieldHeight + KeysGap, PressedItem);
        }
    }

    public override int ItemAt(Painter painter, int top, int x, int y)
    {
        return _digits ? Keypad.KeyAt(painter, top + FieldHeight + KeysGap, x, y) : NoItem;
    }

    public override void Tap(int item)
    {
        string text = _text.Text;
        char key = Keypad.CharacterOf(item);
        if (key != Keypad.Erase)
        {
            if (text.Length < MaxDigits)
            {
                SetText($"{text}{key}");
            }
        }
        else if (text.Length > 0)
        {
            SetText(text.Substring(0, text.Length - 1));
        }
    }

    /// <summary>A finger that stays on the key that takes a character away takes them all.</summary>
    public override bool CanHold(int item)
    {
        return Keypad.CharacterOf(item) == Keypad.Erase;
    }

    public override void Hold(int item)
    {
        SetText(string.Empty);
    }
}
