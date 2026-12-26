namespace GlieseOS.Ui.Blocks;

/// <summary>What the keys under a field type.</summary>
internal enum FieldKeys
{
    /// <summary>The field has no keys.</summary>
    None,

    /// <summary>Four numbers with a dot between two.</summary>
    Address,

    /// <summary>The hours and the minutes, a colon between them.</summary>
    Time,

    /// <summary>The day, the month and the year, with a slash between two.</summary>
    Date,

    /// <summary>The minutes and the seconds of a length of time, and its hours before them.</summary>
    Duration
}
