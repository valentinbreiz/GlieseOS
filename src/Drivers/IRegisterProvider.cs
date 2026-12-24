namespace GlieseOS.Drivers;

/// <summary>
/// Registers that are not the machine's: what a bench gives a node so that its driver runs
/// against a model of the hardware. A node of the watch has none, and its driver maps the
/// node's memory windows.
/// </summary>
internal interface IRegisterProvider
{
    /// <summary>The registers that stand for the node's resource at <paramref name="resourceIndex"/>.</summary>
    IRegisters Open(int resourceIndex);
}
