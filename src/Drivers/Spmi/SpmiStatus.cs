namespace GlieseOS.Drivers.Spmi;

/// <summary>How a transfer on an SPMI bus ended.</summary>
internal enum SpmiStatus
{
    /// <summary>Every byte went through.</summary>
    Done,

    /// <summary>The controller knows no peripheral at that address: nothing was asked.</summary>
    NoPeripheral,

    /// <summary>The controller does not let this processor read there, or nothing lets it write there.</summary>
    Denied,

    /// <summary>The device did not answer as it should.</summary>
    Failed,

    /// <summary>The controller let the command go without running it.</summary>
    Dropped,

    /// <summary>The controller did not finish in time.</summary>
    Timeout,
}
