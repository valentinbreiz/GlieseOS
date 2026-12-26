namespace GlieseOS.Drivers.Spmi;

/// <summary>How a read on an SPMI bus ended.</summary>
internal enum SpmiStatus
{
    /// <summary>Every byte was read.</summary>
    Done,

    /// <summary>The controller knows no peripheral at that address: nothing was asked.</summary>
    NoPeripheral,

    /// <summary>The controller does not let this processor read there.</summary>
    Denied,

    /// <summary>The device did not answer as it should.</summary>
    Failed,

    /// <summary>The controller let the command go without running it.</summary>
    Dropped,

    /// <summary>The controller did not finish in time.</summary>
    Timeout,
}
