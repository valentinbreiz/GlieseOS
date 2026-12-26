using System.Collections.Generic;
using System.Drawing;
using Aura.UI.Skin;
using GlieseOS.Apps;

namespace GlieseOS.Ui.Blocks;

/// <summary>
/// A ListBox. On a phone it is a frame that scrolls its own rows; on the watch its rows are
/// rows of the screen's column, which scrolls as a whole, each a shape as wide as the round
/// panel leaves room for. What a phone writes on the right of a row goes on its second line.
/// </summary>
internal sealed class ListBlock : Block
{
    private const int RowGap = 6;
    private const int Radius = 26;
    private const int Padding = 22;
    private const int IconPadding = 12;
    private const int IconGap = 14;
    private const int VerticalPadding = 10;

    /// <summary>The height of a row of one line, without a picture and with one.</summary>
    private const int PlainRowHeight = 64;
    private const int IconRowHeight = 76;

    /// <summary>The square a row of an app has its letter on, the size of the skin's pictures.</summary>
    private const int LetterSquare = 56;
    private const int LetterRadius = 14;

    /// <summary>What stands between a row's note and its detail on its second line.</summary>
    private const string DetailSeparator = " \u00B7 ";

    /// <summary>The most lines the text of a list with no row takes.</summary>
    private const int MaxEmptyLines = 6;

    private static readonly string[] s_iconNames = ["folder", "file", "document", "music", "picture", "text", "video", "app", "personalization", "time", "network"];

    private readonly List<ListItem> _items = [];
    private readonly List<FittedText> _emptyLines = [];
    private readonly Frame _markOn = WatchSkin.GetFrame("check.mark.on");
    private readonly Frame _markOff = WatchSkin.GetFrame("check.mark.off");

    private readonly string? _onChange;
    private readonly string? _onTap;
    private readonly string? _onHold;
    private readonly string? _onMark;
    private readonly string? _onEnd;

    private string _emptyText = string.Empty;
    private int _selectedIndex = NoItem;
    private bool _marking;

    /// <summary>How many rows the list had when the app was last told that its end nears.</summary>
    private int _endTold;

    public override int SelectedIndex
    {
        get => _selectedIndex;
        set
        {
            int index = value >= 0 && value < _items.Count ? value : NoItem;
            if (index == _selectedIndex)
            {
                return;
            }

            _selectedIndex = index;
            Host.Touch();
        }
    }

    public override bool Marking
    {
        get => _marking;
        set
        {
            if (value == _marking)
            {
                return;
            }

            _marking = value;
            if (!value)
            {
                for (int i = 0; i < _items.Count; i++)
                {
                    _items[i].Marked = false;
                }
            }

            Host.Touch();
        }
    }

    /// <param name="onChange">The event raised when a tap selected another row, null for none.</param>
    /// <param name="onTap">The event raised when a row was tapped.</param>
    /// <param name="onHold">The event raised when a finger stayed on a row.</param>
    /// <param name="onMark">The event raised when a tap turned a row's mark.</param>
    /// <param name="onEnd">The event raised when the last rows near the panel.</param>
    public ListBlock(AppHost host, string? onChange, string? onTap, string? onHold, string? onMark, string? onEnd) : base(host, "ListBox")
    {
        _onChange = onChange;
        _onTap = onTap;
        _onHold = onHold;
        _onMark = onMark;
        _onEnd = onEnd;
    }

    /// <summary>What the list says while it has no row.</summary>
    public override void SetText(string text)
    {
        if (text == _emptyText)
        {
            return;
        }

        _emptyText = text;
        Host.Touch();
    }

    public override string GetText()
    {
        return _emptyText;
    }

    public override void SetRows(IReadOnlyList<ListRow> rows)
    {
        _items.Clear();
        _selectedIndex = NoItem;
        _endTold = 0;
        AddRows(rows);
    }

    public override void SetItems(IReadOnlyList<string> items)
    {
        List<ListRow> rows = [];
        for (int i = 0; i < items.Count; i++)
        {
            string item = items[i];
            int tab = item.IndexOf('\t');
            rows.Add(tab < 0 ? new ListRow(RowIcon.None, item, string.Empty, string.Empty) : new ListRow(RowIcon.None, item.Substring(0, tab), string.Empty, item.Substring(tab + 1)));
        }

        SetRows(rows);
    }

    public override void AddRows(IReadOnlyList<ListRow> rows)
    {
        for (int i = 0; i < rows.Count; i++)
        {
            ListRow row = rows[i];
            string second = row.Note.Length > 0 && row.Detail.Length > 0 ? $"{row.Note}{DetailSeparator}{row.Detail}" : $"{row.Note}{row.Detail}";
            _items.Add(new ListItem(IconOf(row.Icon), row.Title, second));
        }

        Host.Touch();
    }

    /// <summary>Tells the app that the end of its list nears, once for the rows it has: it may add more.</summary>
    public void TellEnd()
    {
        if (_onEnd is null || _items.Count == 0 || _items.Count == _endTold)
        {
            return;
        }

        _endTold = _items.Count;
        Host.Raise(_onEnd);
    }

    /// <summary>Gives the list a row for each app, with the app's first letter on a square as its picture.</summary>
    public void SetApps(List<string> names)
    {
        _items.Clear();
        for (int i = 0; i < names.Count; i++)
        {
            string name = names[i];
            _items.Add(new ListItem(null, name, string.Empty)
            {
                Letter = name.Length == 0 ? string.Empty : name.Substring(0, 1)
            });
        }

        _selectedIndex = NoItem;
        Host.Touch();
    }

    public override void ShowRow(int index)
    {
        if (index >= 0 && index < _items.Count)
        {
            Host.ShowRow(this, index);
        }
    }

    public override void SetMark(int index, bool marked)
    {
        if (index < 0 || index >= _items.Count || _items[index].Marked == marked)
        {
            return;
        }

        _items[index].Marked = marked;
        Host.Touch();
    }

    public override void SetAllMarks(bool marked)
    {
        for (int i = 0; i < _items.Count; i++)
        {
            _items[i].Marked = marked;
        }

        Host.Touch();
    }

    public override int[] GetMarks()
    {
        List<int> marks = [];
        for (int i = 0; i < _items.Count; i++)
        {
            if (_items[i].Marked)
            {
                marks.Add(i);
            }
        }

        return marks.ToArray();
    }

    /// <summary>Where the middle of a row is in the list, from the list's top.</summary>
    public int MiddleOf(int index)
    {
        ListItem item = _items[index];
        return item.Top + (item.Height / 2);
    }

    public override void Measure(int width)
    {
        _emptyLines.Clear();
        if (_items.Count == 0)
        {
            List<string> lines = WatchText.Wrap(_emptyText, WatchText.Small, width - (Padding * 2), MaxEmptyLines);
            for (int i = 0; i < lines.Count; i++)
            {
                _emptyLines.Add(new FittedText(lines[i], WatchText.Small));
            }

            Height = _emptyLines.Count * WatchText.Small.LineHeight;
            return;
        }

        int y = 0;
        for (int i = 0; i < _items.Count; i++)
        {
            ListItem item = _items[i];
            item.Top = y;
            if (item.Second.Text.Length > 0)
            {
                item.Height = WatchText.Body.LineHeight + WatchText.Small.LineHeight + (VerticalPadding * 2);
            }
            else
            {
                item.Height = item.Icon is null && item.Letter.Length == 0 ? PlainRowHeight : IconRowHeight;
            }

            y += item.Height + RowGap;
        }

        Height = y - RowGap;
    }

    public override void Draw(Painter painter, int top)
    {
        if (_items.Count == 0)
        {
            DrawEmptyText(painter, top);
            return;
        }

        for (int i = 0; i < _items.Count; i++)
        {
            ListItem item = _items[i];
            int y = top + item.Top;
            if (y + item.Height <= 0)
            {
                continue;
            }

            if (y >= painter.Size)
            {
                break;
            }

            int width = painter.WidthAt(y, item.Height);
            int x = painter.CenterX - (width / 2);
            bool selected = i == _selectedIndex && !_marking;
            Color fill = PressedItem == i ? WatchColors.SurfacePressed : selected ? WatchColors.Accent : WatchColors.Surface;
            Paint.FillRounded(painter.Canvas, x, y, width, item.Height, Radius, fill);

            int textLeft = x + Padding;
            int room = width - (Padding * 2);
            if (item.Icon is not null)
            {
                int iconWidth = WatchSkin.WidthOf(item.Icon);
                WatchSkin.Draw(painter.Canvas, item.Icon, x + IconPadding, y + ((item.Height - WatchSkin.HeightOf(item.Icon)) / 2));
                textLeft = x + IconPadding + iconWidth + IconGap;
                room = width - IconPadding - iconWidth - IconGap - Padding;
            }
            else if (item.Letter.Length > 0)
            {
                int squareTop = y + ((item.Height - LetterSquare) / 2);
                Paint.FillRounded(painter.Canvas, x + IconPadding, squareTop, LetterSquare, LetterSquare, LetterRadius, WatchColors.OfApp(i));
                int letterWidth = WatchText.Measure(item.Letter, WatchText.Body);
                WatchText.Draw(painter.Canvas, item.Letter, WatchText.Body, WatchColors.Text, x + IconPadding + ((LetterSquare - letterWidth) / 2), squareTop + ((LetterSquare - WatchText.Body.LineHeight) / 2));
                textLeft = x + IconPadding + LetterSquare + IconGap;
                room = width - IconPadding - LetterSquare - IconGap - Padding;
            }

            if (_marking)
            {
                Frame mark = item.Marked ? _markOn : _markOff;
                int markWidth = WatchSkin.WidthOf(mark);
                WatchSkin.Draw(painter.Canvas, mark, x + width - Padding - markWidth, y + ((item.Height - WatchSkin.HeightOf(mark)) / 2));
                room -= markWidth + IconGap;
            }

            if (item.Second.Text.Length == 0)
            {
                WatchText.Draw(painter.Canvas, item.Title.For(room), WatchText.Body, WatchColors.Text, textLeft, y + ((item.Height - WatchText.Body.LineHeight) / 2));
                continue;
            }

            WatchText.Draw(painter.Canvas, item.Title.For(room), WatchText.Body, WatchColors.Text, textLeft, y + VerticalPadding);
            WatchText.Draw(painter.Canvas, item.Second.For(room), WatchText.Small, selected ? WatchColors.Text : WatchColors.DimText, textLeft, y + VerticalPadding + WatchText.Body.LineHeight);
        }
    }

    public override int ItemAt(Painter painter, int top, int x, int y)
    {
        for (int i = 0; i < _items.Count; i++)
        {
            ListItem item = _items[i];
            int itemTop = top + item.Top;
            if (y < itemTop || y >= itemTop + item.Height)
            {
                continue;
            }

            int half = painter.WidthAt(itemTop, item.Height) / 2;
            return x >= painter.CenterX - half && x < painter.CenterX + half ? i : NoItem;
        }

        return NoItem;
    }

    public override void Tap(int item)
    {
        if (item < 0 || item >= _items.Count)
        {
            return;
        }

        if (_marking)
        {
            _items[item].Marked = !_items[item].Marked;
            Host.Touch();
            Host.Raise(_onMark);
            return;
        }

        bool changed = item != _selectedIndex;
        SelectedIndex = item;
        if (changed)
        {
            Host.Raise(_onChange);
        }

        Host.Raise(_onTap);
    }

    public override bool CanHold(int item)
    {
        return _onHold is not null && !_marking;
    }

    public override void Hold(int item)
    {
        if (item < 0 || item >= _items.Count || !CanHold(item))
        {
            return;
        }

        SelectedIndex = item;
        Host.Raise(_onHold);
    }

    /// <summary>The frame of a picture, null for <see cref="RowIcon.None"/>.</summary>
    private static Frame? IconOf(RowIcon icon)
    {
        int index = (int)icon - 1;
        return index < 0 || index >= s_iconNames.Length ? null : WatchSkin.GetFrame($"list.icon.{s_iconNames[index]}");
    }

    private void DrawEmptyText(Painter painter, int top)
    {
        for (int i = 0; i < _emptyLines.Count; i++)
        {
            int y = top + (i * WatchText.Small.LineHeight);
            FittedText line = _emptyLines[i];
            int room = painter.WidthAt(y, WatchText.Small.LineHeight) - (Padding * 2);
            int width = line.WidthFor(room);
            WatchText.Draw(painter.Canvas, line.For(room), WatchText.Small, WatchColors.DimText, painter.CenterX - (width / 2), y);
        }
    }
}
