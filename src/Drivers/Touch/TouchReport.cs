namespace GlieseOS.Drivers.Touch;

/// <summary>One report of the touch controller, read at a moment: where the first finger is, if one is down.</summary>
internal struct TouchReport
{
    public TouchReportKind Kind;

    /// <summary>How many fingers are down.</summary>
    public int Fingers;

    /// <summary>Where the first finger down is, in the controller's own range.</summary>
    public int X;
    public int Y;

    /// <summary>For a function page: which function (1 a gesture, 4 a palm) and its code (15 is a tap on a sleeping panel).</summary>
    public byte Function;
    public byte Code;

    /// <summary>Whether a finger is on the panel.</summary>
    public readonly bool Down => Kind == TouchReportKind.Fingers && Fingers > 0;
}
