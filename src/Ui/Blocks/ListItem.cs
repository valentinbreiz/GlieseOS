using Aura.UI.Skin;

namespace GlieseOS.Ui.Blocks;

/// <summary>A row of a list, as the watch draws it: a picture, a title, and a second line under it.</summary>
internal sealed class ListItem
{
    /// <summary>The picture on the left of the row, null for none.</summary>
    public Frame? Icon { get; }

    public FittedText Title { get; }

    /// <summary>The line under the title: the row's note, then what a phone writes on its right. Empty for none.</summary>
    public FittedText Second { get; }

    /// <summary>
    /// A letter drawn on a square of the accent in place of a picture, as a tile of PegasiOS's
    /// Start has: the row of an app, in the list of the apps. Empty for none.
    /// </summary>
    public string Letter { get; set; } = string.Empty;

    public bool Marked { get; set; }

    /// <summary>Where the row's top is in its list, and its height, which the list sets when it is measured.</summary>
    public int Top { get; set; }

    public int Height { get; set; }

    public ListItem(Frame? icon, string title, string second)
    {
        Icon = icon;
        Title = new FittedText(title, WatchText.Body);
        Second = new FittedText(second, WatchText.Small);
    }
}
