using System;
using System.Collections.Generic;
using System.Drawing;
using Aura.UI;
using Aura.UI.Components;
using Cosmos.Kernel.System.Graphics;
using GlieseOS.Apps;
using GlieseOS.Ui.Blocks;

namespace GlieseOS.Ui;

/// <summary>
/// The watch's panel while it shows an app: the blocks of the app's screen in one column,
/// which a finger scrolls as a whole, on a round panel. A phone's screen has a bar at its top
/// and one at its bottom; the watch has neither:
/// <list type="bullet">
/// <item>the time is at the top of the column, over the screen's title;</item>
/// <item>Back is the screen pulled aside, from the panel's left edge to the right;</item>
/// <item>a tap is a press and a release at the same place, however long the finger stays,
/// but on what answers a finger that stays: there it is a hold after half a second.</item>
/// </list>
/// What is outside the circle is painted over in each frame. The pointer's mark is drawn on
/// the screen itself and goes past the circle near the edge: what no frame covers would stay.
/// </summary>
internal sealed class WatchView : Component
{
    /// <summary>The space above the first block and under the last one: the last can then reach the middle of the panel.</summary>
    private const int TopPadding = 22;
    private const int BottomPadding = 104;

    /// <summary>A screen that ends this far above the bottom of the panel stays where it is.</summary>
    private const int RestMargin = 56;

    /// <summary>The space above and under what a dialog holds, which sits in the middle when it is shorter than the panel.</summary>
    private const int DialogPadding = 44;

    /// <summary>How far a finger moves before its press is a scroll, or a pull.</summary>
    private const int DragDistance = 12;

    /// <summary>How long a finger stays for a hold.</summary>
    private const long HoldMilliseconds = 500;

    /// <summary>A pull starts this close to the panel's left edge, and leaves the screen once it is this long.</summary>
    private const int EdgeWidth = 48;
    private const int BackDistance = 90;

    /// <summary>The most a flick scrolls in a second, the speed under which it stops, and the share of its speed it loses in a second.</summary>
    private const int MaxSpeed = 3500;
    private const float StopSpeed = 30f;
    private const float Friction = 3.5f;

    /// <summary>The time a finger's speed is measured over, and how long it may rest before it lifts and still flick.</summary>
    private const long SpeedWindow = 30;
    private const long RestTime = 120;

    /// <summary>The mark that says how far the column is scrolled: its place from the panel's edge, its width, and half the height it spans.</summary>
    private const int MarkInset = 8;
    private const int MarkWidth = 4;
    private const int MarkReach = 70;
    private const int MinThumb = 18;

    /// <summary>What nears the top or the bottom of the panel fades over this height, while the column goes on that way.</summary>
    private const int FadeHeight = 52;

    private readonly List<Block> _blocks = [];
    private readonly Painter _painter;
    private readonly int _size;

    /// <summary>What the panel is outside its circle.</summary>
    private readonly Color _outside;

    /// <summary>For each row of the panel, how far the circle goes on each side of its middle.</summary>
    private readonly int[] _halfChords;

    private AppHost? _host;

    /// <summary>The height of all that is shown, how far it can scroll, and where it starts when it is shorter than the panel.</summary>
    private int _contentHeight;
    private int _maxScroll;
    private int _offset;

    // The finger, from its press to its release.
    private bool _wasDown;
    private bool _tracking;
    private bool _dragging;
    private bool _pulling;
    private bool _held;
    private bool _fromEdge;
    private int _pressX;
    private int _pressY;
    private int _lastY;
    private long _pressTime;
    private Block? _pressedBlock;
    private int _pressedItem = Block.NoItem;

    /// <summary>How far the screen is pulled aside.</summary>
    private int _pull;

    // The speed of the finger while it scrolls, then of the column once it lifted.
    private float _speed;
    private int _speedY;
    private long _speedTime;
    private long _glideTime;
    private float _glideRest;

    /// <summary>The app shown, null before the first one.</summary>
    public AppHost? Host => _host;

    /// <param name="outside">What the panel is outside its circle: transparent only when something behind it covers the screen.</param>
    public WatchView(int x, int y, int size, Color outside) : base(x, y, size, size)
    {
        _size = size;
        _outside = outside;
        _painter = new Painter(GetBuffer(), size);

        int radius = size / 2;
        _halfChords = new int[size];
        for (int row = 0; row < size; row++)
        {
            float dy = row + 0.5f - radius;
            float squared = (radius * radius) - (dy * dy);
            _halfChords[row] = squared <= 0f ? 0 : (int)MathF.Sqrt(squared);
        }
    }

    /// <summary>Shows an app's screen.</summary>
    public void Show(AppHost host)
    {
        ClearPressed();
        _tracking = false;
        _dragging = false;
        _pulling = false;
        _pull = 0;
        _speed = 0f;
        _host = host;

        // A finger that is down already was for what was shown before: it is no press here.
        _wasDown = Gui.Pointer.IsLeftButtonDown;

        // Placed at once: the first frame of a screen is the screen.
        host.Changed = false;
        Place(host);
        MarkDirty();
    }

    /// <summary>The kit's own look under a pointer is not the watch's: <see cref="Step"/> reads the finger.</summary>
    public override void Update()
    {
    }

    /// <summary>Reads the finger and moves what is shown. Call it once a pass while the view is shown.</summary>
    /// <param name="now">The time, in milliseconds.</param>
    public void Step(long now)
    {
        AppHost? host = _host;
        if (host is null)
        {
            return;
        }

        PointerManager pointer = Gui.Pointer;
        int x = pointer.X - AbsoluteX;
        int y = pointer.Y - AbsoluteY;
        bool down = pointer.IsLeftButtonDown;

        if (down && !_wasDown)
        {
            Press(host, x, y, now);
        }
        else if (down && _tracking)
        {
            Move(host, x, y, now);
        }
        else if (!down && _wasDown && _tracking)
        {
            Release(host, now);
        }

        _wasDown = down;
        if (!down)
        {
            Glide(host, now);
        }

        TellEnds(host);
        Refresh();
    }

    /// <summary>Places the screen again when something of it changed.</summary>
    public void Refresh()
    {
        AppHost? host = _host;
        if (host is null || !host.Changed)
        {
            return;
        }

        host.Changed = false;
        Place(host);
        MarkDirty();
    }

    /// <summary>Tells the app when a list's last rows are less than a panel under the one shown.</summary>
    private void TellEnds(AppHost host)
    {
        for (int i = 0; i < _blocks.Count && host.Dialog is null; i++)
        {
            if (_blocks[i] is ListBlock list && _offset + list.Top + list.Height - host.Scroll < _size * 2)
            {
                list.TellEnd();
                return;
            }
        }
    }

    public override void Draw()
    {
        Canvas canvas = GetBuffer();
        AppHost? host = _host;
        canvas.Clear(host is not null && host.Lit ? WatchColors.Accent : WatchColors.Background);
        if (host is not null)
        {
            // What is pulled aside follows the finger by half.
            _painter.CenterX = (_size / 2) + (_pull / 2);

            int scroll = host.Scroll;
            for (int i = 0; i < _blocks.Count; i++)
            {
                Block block = _blocks[i];
                int top = _offset + block.Top - scroll;
                if (block.Height > 0 && top + block.Height > 0 && top < _size)
                {
                    block.Draw(_painter, top);
                }
            }

            Fade(canvas, scroll);
            DrawScrollMark(canvas, scroll);
        }

        // Outside the circle the panel shows nothing of the column.
        int middle = _size / 2;
        for (int row = 0; row < _size; row++)
        {
            int half = _halfChords[row];
            canvas.DrawFilledRectangle(_outside, 0, row, middle - half, 1);
            canvas.DrawFilledRectangle(_outside, middle + half, row, _size - middle - half, 1);
        }
    }

    /// <summary>
    /// Dims what is near the top of the panel while the column has more above, and what is
    /// near its bottom while it has more below: a row that comes in or goes out does it
    /// gradually, where the circle would cut it.
    /// </summary>
    private void Fade(Canvas canvas, int scroll)
    {
        int[]? pixels = canvas.GetBuffer();
        if (pixels is null)
        {
            return;
        }

        bool above = scroll > 0;
        bool below = scroll < _maxScroll;
        for (int i = 0; i < FadeHeight && (above || below); i++)
        {
            int level = i * 256 / FadeHeight;
            if (above)
            {
                Dim(pixels, i, level);
            }

            if (below)
            {
                Dim(pixels, _size - 1 - i, level);
            }
        }
    }

    /// <summary>Dims a row of the panel, inside the circle: 0 is black, 256 as it is.</summary>
    private void Dim(int[] pixels, int row, int level)
    {
        int half = _halfChords[row];
        int start = (row * _size) + (_size / 2) - half;
        int end = start + (half * 2);
        for (int i = start; i < end; i++)
        {
            int color = pixels[i];
            if ((color & 0x00FFFFFF) == 0)
            {
                continue;
            }

            int red = (((color >> 16) & 0xFF) * level) >> 8;
            int green = (((color >> 8) & 0xFF) * level) >> 8;
            int blue = ((color & 0xFF) * level) >> 8;
            pixels[i] = unchecked((int)0xFF000000) | (red << 16) | (green << 8) | blue;
        }
    }

    /// <summary>Measures the blocks shown and puts them one under the other.</summary>
    private void Place(AppHost host)
    {
        host.Collect(_blocks);

        bool dialog = host.Dialog is not null;
        int padding = dialog ? DialogPadding : TopPadding;
        int y = padding;
        bool first = true;
        for (int i = 0; i < _blocks.Count; i++)
        {
            Block block = _blocks[i];
            block.Measure(_painter.MaxWidth);
            if (block.Height > 0 && !first)
            {
                y += block.GapAbove;
            }

            block.Top = y;
            if (block.Height > 0)
            {
                y += block.Height;
                first = false;
            }
        }

        _contentHeight = y + (dialog ? DialogPadding : BottomPadding);

        // A screen whose last block is clear of the bottom of the circle as it is does not scroll.
        bool rests = !dialog && y <= _size - RestMargin;
        _maxScroll = rests ? 0 : Math.Max(0, _contentHeight - _size);
        _offset = dialog && _contentHeight < _size ? (_size - _contentHeight) / 2 : 0;

        ListBlock? list = host.RowToShow;
        if (list is not null)
        {
            // In the middle of the panel, as far as the column scrolls.
            host.Scroll = list.Top + list.MiddleOf(host.RowToShowIndex) - (_size / 2);
            host.ForgetRowToShow();
        }

        host.Scroll = Math.Clamp(host.Scroll, 0, _maxScroll);
        KeepPressed(host);
    }

    /// <summary>
    /// Once the screen was placed again, keeps what the finger is on when it is still under
    /// it, and lets go of it otherwise. A screen is placed again while a finger is down each
    /// time the app's code changes it, and when the minute changes: a tap is not lost to that.
    /// </summary>
    private void KeepPressed(AppHost host)
    {
        Block? block = _pressedBlock;
        if (block is null)
        {
            return;
        }

        int top = _offset + block.Top - host.Scroll;
        if (block.Height > 0 && _blocks.Contains(block) && block.ItemAt(_painter, top, _pressX, _pressY) == _pressedItem)
        {
            return;
        }

        ClearPressed();
    }

    private void Press(AppHost host, int x, int y, long now)
    {
        _tracking = IsOnPanel(x, y);
        if (!_tracking)
        {
            return;
        }

        _pressX = x;
        _pressY = y;
        _lastY = y;
        _pressTime = now;
        _dragging = false;
        _pulling = false;
        _held = false;
        _fromEdge = x - ((_size / 2) - _halfChords[y]) < EdgeWidth;

        // A finger put down stops what was gliding.
        _speed = 0f;
        _speedY = y;
        _speedTime = now;

        int scroll = host.Scroll;
        for (int i = 0; i < _blocks.Count; i++)
        {
            Block block = _blocks[i];
            int top = _offset + block.Top - scroll;
            if (block.Height <= 0 || y < top || y >= top + block.Height)
            {
                continue;
            }

            int item = block.ItemAt(_painter, top, x, y);
            if (item != Block.NoItem)
            {
                _pressedBlock = block;
                _pressedItem = item;
                block.PressedItem = item;
                MarkDirty();
            }

            return;
        }
    }

    private void Move(AppHost host, int x, int y, long now)
    {
        int dx = x - _pressX;
        int dy = y - _pressY;
        if (!_dragging && !_pulling)
        {
            if (_fromEdge && dx > DragDistance && dx > Math.Abs(dy))
            {
                _pulling = true;
                ClearPressed();
            }
            else if (Math.Abs(dy) > DragDistance)
            {
                _dragging = true;
                _lastY = y;
                _speedY = y;
                _speedTime = now;
                ClearPressed();
            }
            else if (!_held && _pressedBlock is not null && _pressedBlock.CanHold(_pressedItem) && now - _pressTime >= HoldMilliseconds)
            {
                Block block = _pressedBlock;
                int item = _pressedItem;
                _held = true;
                ClearPressed();
                block.Hold(item);
            }
        }

        if (_pulling)
        {
            int pull = Math.Max(0, dx);
            if (pull != _pull)
            {
                _pull = pull;
                MarkDirty();
            }
        }
        else if (_dragging)
        {
            if (y != _lastY)
            {
                ScrollBy(host, _lastY - y);
                _lastY = y;
            }

            long elapsed = now - _speedTime;
            if (elapsed >= SpeedWindow)
            {
                _speed = Math.Clamp((_speedY - y) * 1000f / elapsed, -MaxSpeed, MaxSpeed);
                _speedY = y;
                _speedTime = now;
            }
        }
    }

    private void Release(AppHost host, long now)
    {
        Block? block = _pressedBlock;
        int item = _pressedItem;
        bool tapped = !_dragging && !_pulling && !_held && block is not null;
        bool left = _pulling && _pull >= BackDistance;

        if (_dragging)
        {
            // A finger that rested before it lifted leaves the column where it is.
            if (now - _speedTime > RestTime)
            {
                _speed = 0f;
            }

            _glideTime = now;
            _glideRest = 0f;
        }

        if (_pull != 0)
        {
            _pull = 0;
            MarkDirty();
        }

        ClearPressed();
        _tracking = false;
        _dragging = false;
        _pulling = false;

        if (left)
        {
            host.Back();
        }
        else if (tapped && block is not null)
        {
            block.Tap(item);
        }
    }

    /// <summary>Goes on scrolling after a flick, slower and slower.</summary>
    private void Glide(AppHost host, long now)
    {
        if (_speed == 0f)
        {
            return;
        }

        long elapsed = now - _glideTime;
        if (elapsed <= 0)
        {
            return;
        }

        _glideTime = now;
        _glideRest += _speed * elapsed / 1000f;
        int whole = (int)_glideRest;
        _glideRest -= whole;

        _speed -= _speed * Math.Min(1f, Friction * elapsed / 1000f);
        if (MathF.Abs(_speed) < StopSpeed || (whole != 0 && !ScrollBy(host, whole)))
        {
            _speed = 0f;
        }
    }

    /// <summary>Scrolls the column by that many pixels, as far as it goes.</summary>
    /// <returns>False when it was already at that end.</returns>
    private bool ScrollBy(AppHost host, int delta)
    {
        int scroll = host.Scroll;
        int target = Math.Clamp(scroll + delta, 0, _maxScroll);
        if (target == scroll)
        {
            return false;
        }

        host.Scroll = target;
        MarkDirty();
        return true;
    }

    private void ClearPressed()
    {
        Block? block = _pressedBlock;
        if (block is null)
        {
            return;
        }

        block.PressedItem = Block.NoItem;
        _pressedBlock = null;
        _pressedItem = Block.NoItem;
        MarkDirty();
    }

    private bool IsOnPanel(int x, int y)
    {
        if (y < 0 || y >= _size)
        {
            return false;
        }

        int fromMiddle = Math.Abs(x - (_size / 2));
        return fromMiddle <= _halfChords[y];
    }

    /// <summary>
    /// On the panel's right edge, along the circle: a line as long as the column, and on it a
    /// lighter part where the panel is. Nothing for a column that fits.
    /// </summary>
    private void DrawScrollMark(Canvas canvas, int scroll)
    {
        if (_maxScroll <= 0)
        {
            return;
        }

        int middle = _size / 2;
        int track = MarkReach * 2;
        int thumb = Math.Max(MinThumb, track * _size / _contentHeight);
        int thumbTop = middle - MarkReach + ((track - thumb) * scroll / _maxScroll);
        int radius = middle - MarkInset;

        for (int row = middle - MarkReach; row < middle + MarkReach; row++)
        {
            float dy = row + 0.5f - middle;
            int x = middle + (int)MathF.Sqrt((radius * radius) - (dy * dy)) - MarkWidth;
            bool onThumb = row >= thumbTop && row < thumbTop + thumb;
            canvas.DrawFilledRectangle(onThumb ? WatchColors.DimText : WatchColors.Surface, x, row, MarkWidth, 1);
        }
    }
}
