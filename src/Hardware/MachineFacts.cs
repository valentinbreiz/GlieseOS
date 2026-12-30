// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

namespace GlieseOS.Hardware;

/// <summary>
/// What the kernel found of the machine when it started, as the "system" interface gives it
/// to an app. A name is the one a driver gave, empty for a part the kernel did not find.
/// </summary>
internal sealed class MachineFacts
{
    /// <summary>Whether the machine is a watch or a phone.</summary>
    public DeviceForm Form { get; init; }

    /// <summary>The width of the panel the device draws on, in pixels.</summary>
    public int PanelWidth { get; init; }

    /// <summary>The height of the panel, in pixels.</summary>
    public int PanelHeight { get; init; }

    /// <summary>The display that drives the panel.</summary>
    public string Display { get; init; } = string.Empty;

    /// <summary>How many cores of the processor are online.</summary>
    public int Cores { get; init; }

    /// <summary>The machine's memory, in megabytes.</summary>
    public int RamMegabytes { get; init; }

    /// <summary>The first disk.</summary>
    public string Disk { get; init; } = string.Empty;

    /// <summary>The size of that disk, in megabytes.</summary>
    public int DiskMegabytes { get; init; }

    /// <summary>The pointer that stands for the finger.</summary>
    public string Pointer { get; init; } = string.Empty;

    /// <summary>The kernel, with its version.</summary>
    public string Kernel { get; init; } = string.Empty;
}
