using System.Drawing;

namespace GlieseOS.Ui;

/// <summary>
/// The colors of the watch's screens: those of PegasiOS's skin, on the black an OLED panel
/// leaves unlit.
/// </summary>
internal static class WatchColors
{
    public static readonly Color Background = Color.Black;

    /// <summary>What a row, a field or a quiet button is filled with.</summary>
    public static readonly Color Surface = Color.FromArgb(0xFF, 0x16, 0x21, 0x3A);

    /// <summary>The same under the finger.</summary>
    public static readonly Color SurfacePressed = Color.FromArgb(0xFF, 0x26, 0x38, 0x5E);

    public static readonly Color Text = Color.White;

    /// <summary>The text that says less: a label over its value, a note.</summary>
    public static readonly Color DimText = Color.FromArgb(0xFF, 0x9F, 0xB0, 0xC8);

    /// <summary>The text of what cannot be used now.</summary>
    public static readonly Color OffText = Color.FromArgb(0xFF, 0x4A, 0x56, 0x6E);

    /// <summary>The colors the apps take in turn in their list, when they are not in the accent: those of the phone's tiles.</summary>
    private static readonly Color[] s_apps =
    [
        Color.FromArgb(0xFF, 0x2F, 0x8F, 0xE8),
        Color.FromArgb(0xFF, 0x2E, 0xA8, 0x7E),
        Color.FromArgb(0xFF, 0xD9, 0x7A, 0x2B)
    ];

    /// <summary>
    /// The watch's accent, which the skin's pictures are painted in too. It is the accent the
    /// skin is drawn in until the watch takes another.
    /// </summary>
    public static Color Accent { get; set; } = Color.FromArgb(0xFF, 0x2F, 0x8F, 0xE8);

    /// <summary>The accent under the finger, and the color of a screen's title.</summary>
    public static Color AccentLight { get; set; } = Color.FromArgb(0xFF, 0x7C, 0xC4, 0xFF);

    /// <summary>The color of an app of the list, by its place there.</summary>
    public static Color OfApp(int index)
    {
        return WatchSettings.AccentTiles ? Accent : s_apps[index % s_apps.Length];
    }
}
