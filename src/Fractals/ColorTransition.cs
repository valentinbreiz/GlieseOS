namespace GlieseOS.Fractals;

/// <summary>A color of a palette, as 0xRRGGBB, and where it is in it, from 0 to 1.</summary>
internal readonly record struct ColorTransition(int Rgb, double Position);
