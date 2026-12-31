namespace GlieseOS.Drivers.Rpm;

/// <summary>What a machine says of its RPM, as the access object of the RPM's node: the voltages it wants turned on, and nothing else is asked for.</summary>
internal sealed class RpmBoard
{
    /// <param name="supplies">The voltages to turn on.</param>
    /// <param name="bench">The registers of a bench, null on the machine itself.</param>
    public RpmBoard(RpmSupply[] supplies, IRegisterProvider? bench)
    {
        Supplies = supplies;
        Bench = bench;
    }

    public RpmSupply[] Supplies { get; }

    /// <summary>The registers a bench puts in the place of the node's memory windows.</summary>
    public IRegisterProvider? Bench { get; }
}
