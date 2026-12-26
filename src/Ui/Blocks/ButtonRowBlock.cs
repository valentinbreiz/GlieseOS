using System;
using System.Collections.Generic;
using GlieseOS.Apps;

namespace GlieseOS.Ui.Blocks;

/// <summary>
/// A horizontal Stack of Buttons: side by side, each with an equal share of the row, or one
/// under the other when a word is too long for its share. One that is hidden leaves its place
/// to the others.
/// </summary>
internal sealed class ButtonRowBlock : Block
{
    private const int MaxRowWidth = 332;
    private const int Gap = 10;

    private readonly List<ButtonBlock> _buttons = [];

    /// <summary>The buttons that are shown, which <see cref="Measure"/> lists, and whether they are one under the other.</summary>
    private readonly List<ButtonBlock> _shown = [];
    private bool _stacked;

    /// <summary>The width a share has at least: what the longest word takes.</summary>
    private int _minShare;

    public override int GapAbove => 16;

    public ButtonRowBlock(AppHost host) : base(host, "Stack")
    {
    }

    public void Add(ButtonBlock button)
    {
        _buttons.Add(button);
    }

    public override void Measure(int width)
    {
        _shown.Clear();
        _minShare = 0;
        for (int i = 0; i < _buttons.Count; i++)
        {
            if (!_buttons[i].Hidden)
            {
                _shown.Add(_buttons[i]);
                _minShare = Math.Max(_minShare, _buttons[i].SharedWidth);
            }
        }

        int count = _shown.Count;
        _stacked = count < 2 || _minShare > ShareOf(Math.Min(width, MaxRowWidth));
        int rows = _stacked ? count : 1;
        Height = count == 0 ? 0 : (rows * ButtonBlock.ButtonHeight) + ((rows - 1) * Gap);
    }

    public override void Draw(Painter painter, int top)
    {
        Place(painter, top, out int left, out int share);
        for (int i = 0; i < _shown.Count; i++)
        {
            ButtonBlock button = _shown[i];
            button.PressedItem = PressedItem == i ? 0 : NoItem;
            if (_stacked)
            {
                button.Draw(painter, TopOf(i, top));
            }
            else
            {
                button.DrawShared(painter, left + (i * (share + Gap)), top, share);
            }
        }
    }

    public override int ItemAt(Painter painter, int top, int x, int y)
    {
        Place(painter, top, out int left, out int share);
        for (int i = 0; i < _shown.Count; i++)
        {
            ButtonBlock button = _shown[i];
            int start = left + (i * (share + Gap));
            bool inside = _stacked
                ? button.ItemAt(painter, TopOf(i, top), x, y) != NoItem
                : button.TakesTap && x >= start && x < start + share && y >= top && y < top + ButtonBlock.ButtonHeight;
            if (inside)
            {
                return i;
            }
        }

        return NoItem;
    }

    public override void Tap(int item)
    {
        if (item >= 0 && item < _shown.Count)
        {
            _shown[item].Tap(0);
        }
    }

    /// <summary>Where the first button is across the panel, and how wide each is.</summary>
    private void Place(Painter painter, int top, out int left, out int share)
    {
        int count = Math.Max(1, _shown.Count);
        share = Math.Max(_minShare, ShareOf(Math.Min(painter.WidthAt(top, ButtonBlock.ButtonHeight), MaxRowWidth)));
        left = painter.CenterX - (((share * count) + (Gap * (count - 1))) / 2);
    }

    private int ShareOf(int width)
    {
        int count = Math.Max(1, _shown.Count);
        return (width - (Gap * (count - 1))) / count;
    }

    private static int TopOf(int row, int top)
    {
        return top + (row * (ButtonBlock.ButtonHeight + Gap));
    }
}
