namespace GlieseOS.Drivers.Wifi;

/// <summary>
/// The three files the WiFi chip is given each time it is turned on, as the watch's own
/// system ships them: the firmware its processor runs, the settings of this board (its
/// crystal, its antennas, its power tables), and the table of what each country allows.
/// They are Broadcom's and are not in this repository: a build is told where they are.
/// </summary>
internal sealed class WifiFirmware
{
    /// <param name="image">The firmware, as it goes into the chip's memory.</param>
    /// <param name="settings">The settings file, as text.</param>
    /// <param name="regulatory">The regulatory table; empty when there is none.</param>
    public WifiFirmware(byte[] image, byte[] settings, byte[] regulatory)
    {
        Image = image;
        Settings = settings;
        Regulatory = regulatory;
    }

    public byte[] Image { get; }

    public byte[] Settings { get; }

    public byte[] Regulatory { get; }
}
