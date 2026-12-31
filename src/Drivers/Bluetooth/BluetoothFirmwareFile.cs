using System.IO;

namespace GlieseOS.Drivers.Bluetooth;

/// <summary>
/// The Bluetooth chip's firmware as a build holds it: a file embedded in the kernel when the
/// build was told where it is (<c>-p:BluetoothFirmware=&lt;folder&gt;</c>, GlieseOS.csproj),
/// under the name Wear OS ships it with. It is Broadcom's and is not in this repository. A
/// build that was not told holds none.
/// </summary>
internal static class BluetoothFirmwareFile
{
    private const string ResourceName = "GlieseOS/Bluetooth/BCM4381A1_SIP.hcd";

    /// <summary>The firmware this build holds; null when it holds none.</summary>
    public static byte[]? Load()
    {
        using Stream? stream = typeof(BluetoothFirmwareFile).Assembly.GetManifestResourceStream(ResourceName);
        if (stream is null)
        {
            return null;
        }

        byte[] bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }
}
