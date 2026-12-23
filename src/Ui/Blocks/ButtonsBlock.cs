using System;
using System.Drawing;
using Aura.UI.Skin;
using GlieseOS.Apps;

namespace GlieseOS.Ui.Blocks;

/// <summary>
/// The buttons of a dialog, at its end: a round one that leaves it, and beside it the one
/// that goes on, in the accent, with the word the layout gives it. A dialog that only tells
/// has one button, with its word.
/// </summary>
internal sealed class ButtonsBlock : Block
{
    /// <summary>The item that leaves the dialog, and the one that goes on.</summary>
    public const int Cancel = 0;
    public const int Accept = 1;

    private const int ButtonHeight = 64;
    private const int ButtonGap = 12;
    private const int TextPadding = 28;
    private const int MinTextButtonWidth = 132;

    private readonly Frame _cancelGlyph = WatchSkin.GetFrame("button.command.cancel");
    private readonly string _cancelText;
    private readonly string? _acceptText;

    public override int GapAbove => 20;

    /// <param name="cancelText">What the button that leaves the dialog says, when it is the only one.</param>
    /// <param name="acceptText">What the button that goes on says, null for a dialog that only tells.</param>
    public ButtonsBlock(AppHost host, string cancelText, string? acceptText) : base(host, "Dialog")
    {
        _cancelText = cancelText;
        _acceptText = acceptText;
    }

    public override void Measure(int width)
    {
        Height = ButtonHeight;
    }

    public override void Draw(Painter painter, int top)
    {
        Place(painter, out int cancelLeft, out int cancelWidth, out int acceptLeft, out int acceptWidth);

        Color cancelFill = PressedItem == Cancel ? WatchColors.SurfacePressed : WatchColors.Surface;
        Paint.FillRounded(painter.Canvas, cancelLeft, top, cancelWidth, ButtonHeight, ButtonHeight / 2, cancelFill);
        if (_acceptText is null)
        {
            DrawWord(painter, _cancelText, cancelLeft, cancelWidth, top);
            return;
        }

        WatchSkin.Draw(
            painter.Canvas,
            _cancelGlyph,
            cancelLeft + ((cancelWidth - WatchSkin.WidthOf(_cancelGlyph)) / 2),
            top + ((ButtonHeight - WatchSkin.HeightOf(_cancelGlyph)) / 2));

        Color acceptFill = PressedItem == Accept ? WatchColors.AccentLight : WatchColors.Accent;
        Paint.FillRounded(painter.Canvas, acceptLeft, top, acceptWidth, ButtonHeight, ButtonHeight / 2, acceptFill);
        DrawWord(painter, _acceptText, acceptLeft, acceptWidth, top);
    }

    public override int ItemAt(Painter painter, int top, int x, int y)
    {
        if (y < top || y >= top + ButtonHeight)
        {
            return NoItem;
        }

        Place(painter, out int cancelLeft, out int cancelWidth, out int acceptLeft, out int acceptWidth);
        if (x >= cancelLeft && x < cancelLeft + cancelWidth)
        {
            return Cancel;
        }

        return _acceptText is not null && x >= acceptLeft && x < acceptLeft + acceptWidth ? Accept : NoItem;
    }

    public override void Tap(int item)
    {
        if (item == Cancel)
        {
            Host.CloseDialog(false);
        }
        else if (item == Accept && _acceptText is not null)
        {
            Host.CloseDialog(true);
        }
    }

    /// <summary>Where the buttons are across the panel, in its middle.</summary>
    private void Place(Painter painter, out int cancelLeft, out int cancelWidth, out int acceptLeft, out int acceptWidth)
    {
        if (_acceptText is null)
        {
            cancelWidth = Math.Max(MinTextButtonWidth, WatchText.Measure(_cancelText, WatchText.Body) + (TextPadding * 2));
            cancelLeft = painter.CenterX - (cancelWidth / 2);
            acceptLeft = 0;
            acceptWidth = 0;
            return;
        }

        cancelWidth = ButtonHeight;
        acceptWidth = Math.Max(MinTextButtonWidth, WatchText.Measure(_acceptText, WatchText.Body) + (TextPadding * 2));
        cancelLeft = painter.CenterX - ((cancelWidth + ButtonGap + acceptWidth) / 2);
        acceptLeft = cancelLeft + cancelWidth + ButtonGap;
    }

    private static void DrawWord(Painter painter, string word, int left, int width, int top)
    {
        int wordWidth = WatchText.Measure(word, WatchText.Body);
        WatchText.Draw(painter.Canvas, word, WatchText.Body, WatchColors.Text, left + ((width - wordWidth) / 2), top + ((ButtonHeight - WatchText.Body.LineHeight) / 2));
    }
}
