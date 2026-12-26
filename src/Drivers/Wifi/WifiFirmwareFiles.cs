using System.IO;

namespace GlieseOS.Drivers.Wifi;

/// <summary>
/// The WiFi chip's firmware as a build holds it: three files embedded in the kernel when the
/// build was told where they are (<c>-p:WifiFirmware=&lt;folder&gt;</c>, GlieseOS.csproj),
/// under the names Wear OS ships them with. A build that was not told holds none.
/// </summary>
internal static class WifiFirmwareFiles
{
    /// <summary>What starts the name of each of the three embedded files (GlieseOS.csproj).</summary>
    private const string Prefix = "GlieseOS/Wifi/";

    private const string ImageName = "fw_bcmdhd.bin";
    private const string SettingsName = "bcmdhd.cal";
    private const string RegulatoryName = "bcmdhd_clm.blob";

    /// <summary>The firmware this build holds; null when it holds none.</summary>
    public static WifiFirmware? Load()
    {
        byte[]? image = Read(ImageName);
        byte[]? settings = Read(SettingsName);
        if (image is null || settings is null)
        {
            return null;
        }

        return new WifiFirmware(image, settings, Read(RegulatoryName) ?? []);
    }

    private static byte[]? Read(string name)
    {
        using Stream? stream = typeof(WifiFirmwareFiles).Assembly.GetManifestResourceStream($"{Prefix}{name}");
        if (stream is null)
        {
            return null;
        }

        // Read into an array of the file's own length: the firmware is a megabyte, and a
        // buffer that grows would hold it twice.
        byte[] bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }
}
