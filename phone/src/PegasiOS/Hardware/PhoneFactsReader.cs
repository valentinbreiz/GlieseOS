// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;
using Cosmos.Kernel.HAL.Devices.Storage;
using Cosmos.Kernel.System.Diagnostics;
using Cosmos.Kernel.System.Graphics;
using Cosmos.Kernel.System.Storage;
using Sys = Cosmos.Kernel.System;

namespace PegasiOS.Hardware;

/// <summary>
/// Reads what the running kernel sees of the machine (<see cref="PhoneFacts"/>). Every value
/// is read from the kernel at boot, none is copied from the PinePhone's data sheet: an app
/// that shows them shows what was found, so it tells a wrong VM setup from a right one.
/// </summary>
internal static class PhoneFactsReader
{
    private const ulong BytesPerMegabyte = 1024UL * 1024UL;

    public static PhoneFacts Read(Canvas canvas)
    {
        DisplayDevice? display = DisplayManager.Primary;
        IBlockDevice? disk = StorageManager.PrimaryDevice;

        return new PhoneFacts
        {
            PanelWidth = canvas.Width,
            PanelHeight = canvas.Height,
            Display = display?.Name ?? string.Empty,
            Cores = (int)SchedulerDiagnostics.CpuCount,
            RamMegabytes = Megabytes(MemoryDiagnostics.RamSizeBytes),
            Disk = disk?.Name ?? string.Empty,
            DiskMegabytes = disk is null ? 0 : Megabytes(disk.BlockCount * disk.BlockSize),
            Pointer = FindPointer() ?? string.Empty,
            Kernel = "Cosmos " + Sys.Kernel.VersionString
        };
    }

    private static int Megabytes(ulong bytes)
    {
        return (int)Math.Min(bytes / BytesPerMegabyte, int.MaxValue);
    }

    /// <summary>The name of the first pointer a driver published, or null without one.</summary>
    private static string? FindPointer()
    {
        int count = DriverDiagnostics.DeviceCount;
        for (int i = 0; i < count; i++)
        {
            if (DriverDiagnostics.TryGetDevice(i, out PublishedDeviceInfo info)
                && info.Kind == PublishedDeviceKind.Pointer
                && !info.IsWithdrawn)
            {
                return info.Name;
            }
        }

        return null;
    }
}
