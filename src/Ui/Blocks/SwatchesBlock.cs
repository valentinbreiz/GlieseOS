using System;
using System.Collections.Generic;
using System.Drawing;
using GlieseOS.Apps;

namespace GlieseOS.Ui.Blocks;

/// <summary>
/// Swatches: a grid of colors a finger picks one of. On the watch each is a disc, five a row,
/// and the one chosen has a ring.
/// </summary>
internal sealed class SwatchesBlock : Block
{
    private const int Columns = 5;
    private const int Diameter = 56;
    private const int RowGap = 12;

    /// <summary>The most space between two discs of a row, and the least where the panel is narrow.</summary>
    private const int MaxGap = 16;
    private const int MinGap = 4;

    /// <summary>The ring of the color chosen, and the space between it and the color.</summary>
    private const int RingWidth = 4;
    private const int RingGap = 4;

    private readonly List<Color> _colors = [];
    private readonly string? _onChange;

    private int _selectedIndex = NoItem;

    public override int SelectedIndex
    {
        get => _selectedIndex;
        set
        {
            int index = value >= 0 && value < _colors.Count ? value : NoItem;
            if (index == _selectedIndex)
            {
                return;
            }

            _selectedIndex = index;
            Host.Touch();
        }
    }

    /// <param name="onChange">The event raised when a tap chose another color, null for none.</param>
    public SwatchesBlock(AppHost host, string? onChange) : base(host, "Swatches")
    {
        _onChange = onChange;
    }

    public override void SetColors(IReadOnlyList<int> colors)
    {
        _colors.Clear();
        for (int i = 0; i < colors.Count; i++)
        {
            int rgb = colors[i];
            _colors.Add(Color.FromArgb(0xFF, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF));
        }

        _selectedIndex = NoItem;
        Host.Touch();
    }

    public override void Measure(int width)
    {
        int rows = (_colors.Count + Columns - 1) / Columns;
        Height = rows == 0 ? 0 : (rows * Diameter) + ((rows - 1) * RowGap);
    }

    public override void Draw(Painter painter, int top)
    {
        for (int i = 0; i < _colors.Count; i++)
        {
            Place(painter, top, i, out int x, out int y);
            if (i != _selectedIndex)
            {
                Paint.FillDisc(painter.Canvas, x, y, Diameter, _colors[i]);
                continue;
            }

            int inset = RingWidth + RingGap;
            Paint.FillDisc(painter.Canvas, x, y, Diameter, WatchColors.Text);
            Paint.FillDisc(painter.Canvas, x + RingWidth, y + RingWidth, Diameter - (RingWidth * 2), WatchColors.Background);
            Paint.FillDisc(painter.Canvas, x + inset, y + inset, Diameter - (inset * 2), _colors[i]);
        }
    }

    public override int ItemAt(Painter painter, int top, int x, int y)
    {
        for (int i = 0; i < _colors.Count; i++)
        {
            Place(painter, top, i, out int left, out int discTop);
            if (x >= left && x < left + Diameter && y >= discTop && y < discTop + Diameter)
            {
                return i;
            }
        }

        return NoItem;
    }

    public override void Tap(int item)
    {
        if (item < 0 || item >= _colors.Count || item == _selectedIndex)
        {
            return;
        }

        SelectedIndex = item;
        Host.Raise(_onChange);
    }

    /// <summary>Where a color's disc is on the panel: the discs of a row share the width the panel leaves it.</summary>
    private void Place(Painter painter, int top, int index, out int x, out int y)
    {
        y = top + (index / Columns * (Diameter + RowGap));
        int room = painter.WidthAt(y, Diameter);
        int gap = Math.Clamp((room - (Columns * Diameter)) / (Columns - 1), MinGap, MaxGap);
        int rowWidth = (Columns * Diameter) + ((Columns - 1) * gap);
        x = painter.CenterX - (rowWidth / 2) + (index % Columns * (Diameter + gap));
    }
}
