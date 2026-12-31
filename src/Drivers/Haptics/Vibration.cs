namespace GlieseOS.Drivers.Haptics;

/// <summary>A vibration: how strong, 255 being all the chip has, and how long.</summary>
/// <param name="Level">Its strength. One that lasts is held to <see cref="Cs40l26.MostLevelHeld"/>.</param>
/// <param name="Milliseconds">Its length. The chip counts it by four.</param>
internal readonly record struct Vibration(byte Level, int Milliseconds);
