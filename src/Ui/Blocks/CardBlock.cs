using System;
using System.Collections.Generic;
using System.Drawing;
using Aura.UI.Skin;
using GlieseOS.Apps;

namespace GlieseOS.Ui.Blocks;

/// <summary>
/// A Card: its rows one under the other, close together, each a shape as wide as the round
/// panel leaves room for where it sits. The layout gives it its rows, or the code of an app of
/// the watch's own (<see cref="SetRows"/>), which then asks which was tapped.
/// </summary>
internal sealed class CardBlock : Block
{
    private const int RowGap = 6;
    private const int Radius = 26;
    private const int Padding = 22;
    private const int VerticalPadding = 12;

    /// <summary>The space between a row's text and what is on its right.</summary>
    private const int AccessoryGap = 12;

    /// <summary>The most lines a value, or the label of a switch, takes.</summary>
    private const int MaxLines = 2;

    /// <summary>A row with a switch is at least this high: a finger's width.</summary>
    private const int MinSwitchRowHeight = 76;

    private readonly List<CardRow> _rows = [];
    private readonly Frame _switchOn = WatchSkin.GetFrame("check.on.normal");
    private readonly Frame _switchOff = WatchSkin.GetFrame("check.off.normal");
    private readonly Frame _arrow = WatchSkin.GetFrame("list.arrow");

    private int _selectedIndex = NoItem;

    /// <summary>The row last tapped, or whose switch was last turned.</summary>
    public override int SelectedIndex
    {
        get => _selectedIndex;
        set => _selectedIndex = value;
    }

    public CardBlock(AppHost host) : base(host, "Card")
    {
    }

    /// <summary>Gives the card other rows.</summary>
    public void SetRows(List<CardRow> rows)
    {
        _rows.Clear();
        _rows.AddRange(rows);
        _selectedIndex = NoItem;
        Host.Touch();
    }

    public void Add(CardRow row)
    {
        _rows.Add(row);
    }

    public override void Measure(int width)
    {
        int y = 0;
        for (int i = 0; i < _rows.Count; i++)
        {
            CardRow row = _rows[i];
            row.Top = y;
            row.Lines.Clear();

            int room = width - (Padding * 2);
            if (row.Switch is not null)
            {
                room -= WatchSkin.WidthOf(_switchOn) + AccessoryGap;
                AddLines(row, row.HasBoth ? row.Value : row.Label, room);
                int label = row.HasBoth ? WatchText.Small.LineHeight : 0;
                row.Height = Math.Max(MinSwitchRowHeight, label + (row.Lines.Count * WatchText.Body.LineHeight) + (VerticalPadding * 2));
            }
            else
            {
                if (row.OnClick is not null)
                {
                    room -= WatchSkin.WidthOf(_arrow) + AccessoryGap;
                }

                AddLines(row, row.Value, room);
                row.Height = WatchText.Small.LineHeight + (row.Lines.Count * WatchText.Body.LineHeight) + (VerticalPadding * 2);
            }

            y += row.Height + RowGap;
        }

        Height = _rows.Count == 0 ? 0 : y - RowGap;
    }

    public override void Draw(Painter painter, int top)
    {
        for (int i = 0; i < _rows.Count; i++)
        {
            CardRow row = _rows[i];
            int y = top + row.Top;
            if (y + row.Height <= 0 || y >= painter.Size)
            {
                continue;
            }

            int width = painter.WidthAt(y, row.Height);
            int x = painter.CenterX - (width / 2);
            Color fill = PressedItem == i || PressedItem == SwitchItem(i) ? WatchColors.SurfacePressed : WatchColors.Surface;
            Paint.FillRounded(painter.Canvas, x, y, width, row.Height, Radius, fill);

            int room = width - (Padding * 2);
            if (row.Switch is not null)
            {
                Frame frame = row.Switch.Checked ? _switchOn : _switchOff;
                room -= WatchSkin.WidthOf(frame) + AccessoryGap;
                WatchSkin.Draw(painter.Canvas, frame, x + width - Padding - WatchSkin.WidthOf(frame), y + ((row.Height - WatchSkin.HeightOf(frame)) / 2));

                if (!row.HasBoth)
                {
                    int textTop = y + ((row.Height - (row.Lines.Count * WatchText.Body.LineHeight)) / 2);
                    DrawLines(painter, row, x + Padding, textTop, room);
                    continue;
                }
            }

            if (row.OnClick is not null && row.Switch is null)
            {
                room -= WatchSkin.WidthOf(_arrow) + AccessoryGap;
                WatchSkin.Draw(painter.Canvas, _arrow, x + width - Padding - WatchSkin.WidthOf(_arrow), y + ((row.Height - WatchSkin.HeightOf(_arrow)) / 2));
            }

            WatchText.Draw(painter.Canvas, row.FittedLabel.For(room), WatchText.Small, WatchColors.DimText, x + Padding, y + VerticalPadding);
            DrawLines(painter, row, x + Padding, y + VerticalPadding + WatchText.Small.LineHeight, room);
        }
    }

    public override int ItemAt(Painter painter, int top, int x, int y)
    {
        for (int i = 0; i < _rows.Count; i++)
        {
            CardRow row = _rows[i];
            int rowTop = top + row.Top;
            if (y < rowTop || y >= rowTop + row.Height)
            {
                continue;
            }

            if (row.Switch is null && row.OnClick is null)
            {
                return NoItem;
            }

            int half = painter.WidthAt(rowTop, row.Height) / 2;
            if (x < painter.CenterX - half || x >= painter.CenterX + half)
            {
                return NoItem;
            }

            // Of a row with both, the switch and what is around it is the switch's.
            bool onSwitch = x >= painter.CenterX + half - Padding - WatchSkin.WidthOf(_switchOn) - AccessoryGap;
            return row.HasBoth && onSwitch ? SwitchItem(i) : i;
        }

        return NoItem;
    }

    public override void Tap(int item)
    {
        if (item < 0 || item >= _rows.Count * 2)
        {
            return;
        }

        _selectedIndex = item % _rows.Count;
        CardRow row = _rows[_selectedIndex];
        if (row.Switch is not null && (!row.HasBoth || item != _selectedIndex))
        {
            row.Switch.Checked = !row.Switch.Checked;
            Host.Raise(row.Switch.OnChange);
            return;
        }

        Host.Raise(row.OnClick);
    }

    /// <summary>The item of the switch of a row that has a value too, after those of the rows.</summary>
    private int SwitchItem(int row)
    {
        return _rows[row].HasBoth ? _rows.Count + row : NoItem - 1;
    }

    /// <summary>Puts a text on the lines of a row: one line at least, so that a value not yet given keeps its place.</summary>
    private static void AddLines(CardRow row, string text, int room)
    {
        List<string> lines = WatchText.Wrap(text, WatchText.Body, room, MaxLines);
        if (lines.Count == 0)
        {
            lines.Add(string.Empty);
        }

        for (int i = 0; i < lines.Count; i++)
        {
            row.Lines.Add(new FittedText(lines[i], WatchText.Body));
        }
    }

    private static void DrawLines(Painter painter, CardRow row, int x, int top, int room)
    {
        for (int i = 0; i < row.Lines.Count; i++)
        {
            WatchText.Draw(painter.Canvas, row.Lines[i].For(room), WatchText.Body, WatchColors.Text, x, top + (i * WatchText.Body.LineHeight));
        }
    }
}
