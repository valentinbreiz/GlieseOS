namespace GlieseOS.Drivers.Rpm;

/// <summary>How the driver of a voltage reaches the RPM, and which voltage it is: the access object of its node.</summary>
internal sealed class RpmSupplyAccess
{
    public RpmSupplyAccess(RpmLink link, RpmSupply supply)
    {
        Link = link;
        Supply = supply;
    }

    public RpmLink Link { get; }

    public RpmSupply Supply { get; }
}
