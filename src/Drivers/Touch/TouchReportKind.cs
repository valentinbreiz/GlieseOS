namespace GlieseOS.Drivers.Touch;

/// <summary>What a report of the touch controller holds.</summary>
internal enum TouchReportKind
{
    /// <summary>The fingers on the panel, none included.</summary>
    Fingers,

    /// <summary>The controller's firmware restarted: nothing is on the panel as far as it knows.</summary>
    FirmwareRestarted,

    /// <summary>A function page in place of fingers: a gesture the firmware recognised, or a palm.</summary>
    Function,
}
