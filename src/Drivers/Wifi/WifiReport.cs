using System;

namespace GlieseOS.Drivers.Wifi;

/// <summary>
/// What the WiFi chip's thread says of it at a moment. One is never changed: the thread makes
/// another when something of it does (<see cref="WifiRadio.Report"/>).
/// </summary>
internal sealed class WifiReport
{
    public WifiRadioState State { get; init; }

    /// <summary>The network the chip is on, is joining or did not join; null when it was told none.</summary>
    public WifiKnownNetwork? Network { get; init; }

    /// <summary>The access point it is on, null while it is on none.</summary>
    public WifiNetwork? AccessPoint { get; init; }

    /// <summary>Why it is not on that network.</summary>
    public WifiProblem Problem { get; init; }

    /// <summary>Whether it is looking for the networks around, which it does on a network too.</summary>
    public bool IsLooking { get; init; }

    /// <summary>How many times it looked, and what it heard the last time, the strongest first.</summary>
    public int Looks { get; init; }

    public WifiNetwork[] Heard { get; init; } = [];

    /// <summary>How many times it got on a network: an address given on the one before is none on the next.</summary>
    public int Joins { get; init; }
}
