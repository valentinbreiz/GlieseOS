namespace GlieseOS;

/// <summary>How far the watch got onto a network.</summary>
internal enum WatchNetworkState
{
    /// <summary>The kernel has no network card.</summary>
    NoCard,

    /// <summary>It has one, which is on no network, or no longer.</summary>
    Off,

    /// <summary>An address is being asked for.</summary>
    Asking,

    /// <summary>None was given: it is asked for again a little later.</summary>
    NoAddress,

    /// <summary>The watch has an address.</summary>
    On,
}
