namespace GlieseOS.Fractals;

/// <summary>
/// One of the functions of an <see cref="IteratedFunctions"/>: a point goes to
/// (<paramref name="A"/>x + <paramref name="B"/>y + <paramref name="E"/>,
/// <paramref name="C"/>x + <paramref name="D"/>y + <paramref name="F"/>).
/// </summary>
/// <param name="Chance">How often it is the one taken, from 0 to 1.</param>
internal readonly record struct AffineMap(double A, double B, double C, double D, double E, double F, double Chance);
