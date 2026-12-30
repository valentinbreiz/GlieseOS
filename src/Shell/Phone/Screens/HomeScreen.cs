// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;
using System.Collections.Generic;
using Aura.UI.Components;
using Aura.UI.Layout;
using Aura.UI.Touch;
using GlieseOS.Settings;
using GlieseOS.Shell.Phone.Components;
using GlieseOS.Timekeeping;

namespace GlieseOS.Shell.Phone.Screens;

/// <summary>
/// The first screen: the clock, the date and a tile for each app the phone has, over the
/// wallpaper. The tiles are made again when the phone gets or loses an app. The settings say
/// what the wallpaper is, whether the tiles take the accent, and how the clock counts.
/// </summary>
internal sealed class HomeScreen : Screen
{
    private const int ClockScale = 4;
    private const int ClockTopMargin = 40;
    private const int TilesTopMargin = 56;
    private const int TilesPerRow = 3;

    /// <summary>The frames of the skin the tiles' icons take in turn, one color each.</summary>
    private static readonly string[] s_tileFrames = ["button.tile.1", "button.tile.2", "button.tile.3"];

    /// <summary>The frame of every tile's icon when the tiles take the accent.</summary>
    private const string AccentTileFrame = "button.tile.accent";

    private readonly SystemSettings _settings;
    private readonly ScaledLabel _clock;

    /// <summary>The date, dim, and in white over the fractals, which can be any color. One of the two is shown.</summary>
    private readonly Label _date;
    private readonly Label _whiteDate;

    /// <summary>The rows of tiles, the first and the last of a row against the screen's margins.</summary>
    private readonly GridNode _tiles;

    /// <summary>The picture, read the first time it is shown: a phone whose settings hide it never reads it.</summary>
    private Wallpaper? _wallpaper;

    private bool _wallpaperRead;

    /// <summary>The fractals, null while they are not the wallpaper. They go on while the screen is the one shown.</summary>
    private FractalWallpaper? _fractals;

    /// <summary>What is behind the tiles now: nothing when the picture could not be read.</summary>
    private WallpaperKind _shown = WallpaperKind.None;

    /// <summary>The tiles, left to right and top to bottom.</summary>
    private readonly List<AppTile> _appTiles = [];

    /// <summary>The apps the tiles stand for, to make them again in other colors.</summary>
    private IReadOnlyList<Screen> _apps = [];

    private bool _accentTiles;
    private int _minute = -1;

    public HomeScreen(PhoneShell shell) : base(shell, "Home")
    {
        _settings = shell.Settings;
        _accentTiles = _settings.AccentTiles;
        _clock = new ScaledLabel("00:00", Theme.Colors.Text, ClockScale, 0, 0);
        _date = new Label(string.Empty, LabelKind.Dim, room: ContentWidth);
        Add(_clock, Alignment.Center, ClockTopMargin);
        Add(_date, Alignment.Center);
        _whiteDate = new Label(string.Empty, LabelKind.Body, room: ContentWidth)
        {
            Visible = false
        };
        Add(_whiteDate, Alignment.Center);

        _tiles = new GridNode
        {
            HorizontalAlignment = Alignment.Stretch,
            Margin = new Thickness(0, TilesTopMargin, 0, 0),
            ColumnSpacing = (ContentWidth - (AppTile.TileWidth * TilesPerRow)) / (TilesPerRow - 1)
        };
        for (int i = 0; i < TilesPerRow; i++)
        {
            _tiles.Columns.Add(AppTile.TileWidth);
        }

        AddNode(_tiles);
        ShowWallpaper(_settings.Wallpaper);
        Arrange();
    }

    /// <summary>Makes the tiles, one for each app, in that order: the ones that were there go.</summary>
    public void SetApps(IReadOnlyList<Screen> apps)
    {
        _apps = apps;
        for (int i = 0; i < _appTiles.Count; i++)
        {
            Children.Remove(_appTiles[i]);
            _appTiles[i].Dispose();
        }

        _appTiles.Clear();
        _tiles.Children.Clear();

        RowNode row = new();
        for (int i = 0; i < apps.Count; i++)
        {
            Screen app = apps[i];
            string frame = _accentTiles ? AccentTileFrame : s_tileFrames[i % s_tileFrames.Length];
            AppTile tile = new(app.Name, frame)
            {
                Click = () => Shell.Open(app)
            };
            _appTiles.Add(tile);
            AddChild(tile);

            if (i % TilesPerRow == 0)
            {
                row = new RowNode();
                _tiles.Children.Add(row);
            }

            row.Children.Add(new ComponentNode(tile));
        }

        Arrange();
    }

    /// <summary>Takes what the settings say of the screen: the wallpaper, the tiles' colors and the clock.</summary>
    public void ApplySettings()
    {
        ShowWallpaper(_settings.Wallpaper);
        if (_settings.AccentTiles != _accentTiles)
        {
            _accentTiles = _settings.AccentTiles;
            SetApps(_apps);
        }

        // The clock is written again on the next pass, in the way it counts now.
        _minute = -1;
        MarkDirty();
    }

    public override bool IsLate => _fractals is not null && _fractals.IsLate;

    public override void Tick(DateTime now)
    {
        if (_fractals is not null && _fractals.Step())
        {
            MarkDirty();
        }

        if (now.Minute == _minute)
        {
            return;
        }

        _minute = now.Minute;
        string time = ClockText.Time(now.Hour, now.Minute, _settings.Clock24);
        string date = ClockText.Date(now);
        if (time.Length != _clock.Text.Length || date != _date.Text)
        {
            // Another width: center them again.
            _clock.Text = time;
            _date.Text = date;
            _whiteDate.Text = date;
            Arrange();
            return;
        }

        _clock.Text = time;
    }

    /// <summary>The wallpaper under the tiles: the part of the picture that is under the screen, or the fractals.</summary>
    protected override void DrawBackground()
    {
        if (_shown == WallpaperKind.Picture)
        {
            _wallpaper?.DrawUnder(GetBuffer(), AbsoluteX, AbsoluteY);
        }
        else
        {
            _fractals?.Draw(GetBuffer());
        }
    }

    /// <summary>Shows a wallpaper, reading the picture the first time, or the skin's plain background.</summary>
    private void ShowWallpaper(WallpaperKind wallpaper)
    {
        if (wallpaper == WallpaperKind.Picture && !_wallpaperRead)
        {
            _wallpaperRead = true;
            _wallpaper = Wallpaper.Load(Shell.Width, Shell.Height);
        }

        // The screen starts with the skin's background.
        WallpaperKind shown = wallpaper == WallpaperKind.Picture && _wallpaper is null ? WallpaperKind.None : wallpaper;
        if (shown == _shown)
        {
            return;
        }

        // The wallpaper covers the screen: the skin's background would never show under it.
        _shown = shown;
        _fractals = shown == WallpaperKind.Animated ? new FractalWallpaper(Width, Height) : null;
        _date.Visible = _fractals is null;
        _whiteDate.Visible = _fractals is not null;
        Arrange();
        SetNormalFrame(shown == WallpaperKind.None ? Theme.GetFrame("window.screen") : null);
        MarkDirty();
    }
}
