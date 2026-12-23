namespace GlieseOS.Apps;

/// <summary>
/// A row an app gives a list: a title, and what may go with it. PegasiOS's own
/// (Apps/ListRow.cs), field for field.
/// </summary>
internal readonly struct ListRow
{
    /// <summary>The picture on the left of the row.</summary>
    public RowIcon Icon { get; }

    public string Title { get; }

    /// <summary>A second line under the title, dimmer. Empty for none.</summary>
    public string Note { get; }

    /// <summary>What a phone writes on the right of the row. Empty for nothing.</summary>
    public string Detail { get; }

    public ListRow(RowIcon icon, string title, string note, string detail)
    {
        Icon = icon;
        Title = title;
        Note = note;
        Detail = detail;
    }
}
