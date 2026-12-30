using System.Collections.Generic;
using Cosmos.Kernel.System.Diagnostics;

namespace GlieseOS.Apps;

/// <summary>
/// What the apps and what runs them say: each line goes to the kernel's log. The device's build
/// has nowhere to read that log, so a build with the network diagnostics keeps the last lines
/// for the report too (DiagnosticsReport.cs).
/// </summary>
internal static class AppLog
{
#if NETWORK_DIAGNOSTICS
    private const int MaxLines = 30;

    private static readonly Queue<string> s_lines = new();

    /// <summary>The last lines, oldest first.</summary>
    public static string[] Lines
    {
        get
        {
            lock (s_lines)
            {
                return s_lines.ToArray();
            }
        }
    }
#endif

    /// <summary>Writes a line.</summary>
    /// <param name="source">What says it: an app, or a part of the system.</param>
    public static void Write(string source, string text)
    {
        Log.WriteString($"[{source}] {text}\n");
#if NETWORK_DIAGNOSTICS
        lock (s_lines)
        {
            if (s_lines.Count == MaxLines)
            {
                s_lines.Dequeue();
            }

            s_lines.Enqueue($"{source}: {text}");
        }
#endif
    }
}
