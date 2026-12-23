using System.Collections.Generic;

namespace GlieseOS.Drivers;

/// <summary>
/// The stages the watch's drivers named while they started, kept in memory: Cosmos clears the
/// panel once the drivers have started, so what they read on the way (clock votes, pins, what
/// the serial engine says it is) would be gone by the time anyone looks. A build made to try
/// the drivers shows them on the face. Written from the thread that starts the drivers, read
/// once they have started.
/// </summary>
internal static class DriverTrace
{
    /// <summary>No start names more stages than this; past it the trace stops growing.</summary>
    private const int Capacity = 32;

    private static readonly List<string> s_lines = [];

    /// <summary>The stages named so far, the oldest first.</summary>
    public static IReadOnlyList<string> Lines => s_lines;

    public static void Add(string text)
    {
        if (s_lines.Count < Capacity)
        {
            s_lines.Add(text);
        }
    }
}
