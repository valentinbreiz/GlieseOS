// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;

namespace ClockApp;

/// <summary>When a place puts its clocks an hour forward, and back: the rules in force in 2026.</summary>
internal enum SummerTime
{
    /// <summary>It never does.</summary>
    None,

    /// <summary>The European Union and its neighbours: from the last Sunday of March to the last of October, at 1:00 UTC.</summary>
    Europe,

    /// <summary>The United States and Canada: from the second Sunday of March to the first of November, at 2:00.</summary>
    NorthAmerica,

    /// <summary>The south of Australia: from the first Sunday of October to the first of April, at 2:00 of its winter time.</summary>
    Australia,

    /// <summary>New Zealand: from the last Sunday of September to the first of April, at 2:00 of its winter time.</summary>
    NewZealand
}
