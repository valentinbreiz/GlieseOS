using System;
using System.Collections.Generic;
using System.Drawing;
using Aura.UI.Skin;
using GlieseOS.Apps;

namespace GlieseOS.Ui.Blocks;

/// <summary>
/// A Card: its rows one under the other, close together, each a shape as wide as the round
/// panel leaves room for where it sits.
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

    public CardBlock(AppHost host) : base(host, "Card")
    {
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
                AddLines(row, row.Label, room);
                row.Height = Math.Max(MinSwitchRowHeight, (row.Lines.Count * WatchText.Body.LineHeight) + (VerticalPadding * 2));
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
            Color fill = PressedItem == i ? WatchColors.SurfacePressed : WatchColors.Surface;
            Paint.FillRounded(painter.Canvas, x, y, width, row.Height, Radius, fill);

            int room = width - (Padding * 2);
            if (row.Switch is not null)
            {
                Frame frame = row.Switch.Checked ? _switchOn : _switchOff;
                room -= WatchSkin.WidthOf(frame) + AccessoryGap;
                WatchSkin.Draw(painter.Canvas, frame, x + width - Padding - WatchSkin.WidthOf(frame), y + ((row.Height - WatchSkin.HeightOf(frame)) / 2));

                int textTop = y + ((row.Height - (row.Lines.Count * WatchText.Body.LineHeight)) / 2);
                DrawLines(painter, row, x + Padding, textTop, room);
                continue;
            }

            if (row.OnClick is not null)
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
            return x >= painter.CenterX - half && x < painter.CenterX + half ? i : NoItem;
        }

        return NoItem;
    }

    public override void Tap(int item)
    {
        if (item < 0 || item >= _rows.Count)
        {
            return;
        }

        CardRow row = _rows[item];
        if (row.Switch is not null)
        {
            row.Switch.Checked = !row.Switch.Checked;
            Host.Raise(row.Switch.OnChange);
            return;
        }

        Host.Raise(row.OnClick);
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
