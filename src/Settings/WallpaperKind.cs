// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

namespace GlieseOS.Settings;

/// <summary>
/// What is behind the time, on the watch's face and on the phone's first screen: the cases of
/// the "wallpaper-kind" enum of apps/sdk/wit/pegasi.wit, in that order.
/// </summary>
internal enum WallpaperKind
{
    /// <summary>Nothing.</summary>
    None,

    /// <summary>The sky around 51 Pegasi.</summary>
    Picture,

    /// <summary>Fractals, one after another. On a watch only.</summary>
    Animated
}
