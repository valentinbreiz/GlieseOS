// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using Cosmos.Kernel.System.Graphics;
using GlieseOS.Drivers.Machine;

namespace GlieseOS.Hardware;

/// <summary>
/// Tells a watch from a phone. One image starts on both: a machine the kernel has drivers for
/// is known by its device tree (<see cref="MachineDevices"/>), and any other by its panel.
/// </summary>
internal static class DeviceForms
{
    /// <summary>
    /// The form of the machine. A panel at least half as high again as it is wide is a
    /// phone's. A square one is a watch's, and so is a virtual machine's screen, wider than it
    /// is high, in whose middle the watch's panel is shown.
    /// </summary>
    public static DeviceForm Of(Canvas canvas)
    {
        return MachineDevices.Root is null && canvas.Height * 2 >= canvas.Width * 3 ? DeviceForm.Phone : DeviceForm.Watch;
    }
}
