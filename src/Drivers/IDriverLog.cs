namespace GlieseOS.Drivers;

/// <summary>
/// Where a driver says what it is about to do and what it read. The watch has no serial
/// port: the line is on its panel while the drivers start, so a step that stops the machine
/// is named there. A driver therefore writes a stage before the first access to a block, not
/// after it, and keeps a stage short: the panel is some fifty characters wide.
/// </summary>
internal interface IDriverLog
{
    /// <summary>Writes one line.</summary>
    void Stage(string text);
}
