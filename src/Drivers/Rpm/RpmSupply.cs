namespace GlieseOS.Drivers.Rpm;

/// <summary>A voltage a machine wants turned on, as its description names it: which line of the power chip, and how much.</summary>
internal sealed class RpmSupply
{
    /// <param name="user">What the line feeds, for the log.</param>
    /// <param name="line">The line's number among the power chip's low-dropout ones.</param>
    /// <param name="millivolts">The voltage the machine's own system gives it.</param>
    public RpmSupply(string user, uint line, uint millivolts)
    {
        User = user;
        Line = line;
        Millivolts = millivolts;
    }

    public string User { get; }

    public uint Line { get; }

    public uint Millivolts { get; }
}
