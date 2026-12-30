using System.Diagnostics;
using GlieseOS.Settings;

namespace GlieseOS.Shell.Watch;

/// <summary>
/// What the face costs the watch, for a build with the network diagnostics, whose report says
/// it (DiagnosticsReport.cs). The other builds count nothing.
/// </summary>
internal static class FaceFigures
{
    /// <summary>What the face shows behind the time.</summary>
    public static WallpaperKind Wallpaper { get; set; }

    /// <summary>The frames of the last whole minute, and what one took to draw and show.</summary>
    public static int Frames { get; private set; }

    public static int FrameMicroseconds { get; private set; }

    /// <summary>How many fractals were drawn, the last one and the one that took the longest.</summary>
    public static int Fractals { get; private set; }

    public static string LastFractal { get; private set; } = string.Empty;

    public static string SlowestFractal { get; private set; } = string.Empty;

    private static int s_slowest;

    [Conditional("NETWORK_DIAGNOSTICS")]
    public static void SetFrames(int frames, int microseconds)
    {
        Frames = frames;
        FrameMicroseconds = microseconds;
    }

    /// <param name="milliseconds">The time from its first pixel to its last.</param>
    /// <param name="workMilliseconds">The part of it the processor drew in.</param>
    [Conditional("NETWORK_DIAGNOSTICS")]
    public static void AddFractal(string name, int milliseconds, int workMilliseconds)
    {
        Fractals++;
        LastFractal = $"{name}, {milliseconds} ms, {workMilliseconds} of work";
        if (milliseconds > s_slowest)
        {
            s_slowest = milliseconds;
            SlowestFractal = LastFractal;
        }
    }
}
