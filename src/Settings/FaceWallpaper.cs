using GlieseOS.Shell.Watch;

namespace GlieseOS.Settings;

/// <summary>What the face shows behind the time.</summary>
internal enum FaceWallpaper
{
    /// <summary>Nothing: the dial is black.</summary>
    None,

    /// <summary>GlieseOS's picture (<see cref="Wallpaper"/>).</summary>
    Picture,

    /// <summary>Fractals that draw themselves, one after another (<see cref="Fractals.FractalShow"/>).</summary>
    Animated
}
