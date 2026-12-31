// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;
using System.Diagnostics;
using System.IO;
using Aura.UI.Screens;
using Cosmos.Kernel.System.Diagnostics;
using GlieseOS.Apps.Abi;
using GlieseOS.Notifications;
using GlieseOS.Timekeeping;
using GlieseOS.Wasm;

namespace GlieseOS.Apps.Interfaces;

/// <summary>
/// Makes the interfaces of the system a package can ask for in its manifest, by name. They are
/// all an app can do beyond the elements the system draws for it, which every app reaches
/// through <see cref="AppInterface"/>: a module that imports a function from an interface its
/// package does not name is not loaded.
/// </summary>
internal static class InterfaceFactory
{
    /// <summary>The imports of an interface, for one app.</summary>
    /// <param name="name">The interface's name, as a manifest gives it.</param>
    /// <param name="services">What of the device the interfaces work on.</param>
    /// <param name="writer">Writes what a function returns into the app's memory.</param>
    /// <param name="element">
    /// The element the app has that number for, from the function the app called: it throws a
    /// <see cref="WasmException"/> for a number the app was never given.
    /// </param>
    /// <exception cref="InvalidDataException">The system has no interface of that name.</exception>
    public static WasmImports Create(string name, SystemServices services, AppWriter writer, Func<int, string, ScreenElement> element)
    {
        switch (name)
        {
            case SystemInterface.Name:
                return SystemInterface.Create(services.Facts, services.Network, Uptime, () => SystemClock.Now, services.Settings, writer);
            case SettingsInterface.Name:
                return SettingsInterface.Create(services.Settings, services.Network, writer);
            case BluetoothInterface.Name:
                return BluetoothInterface.Create(writer);
            case NotificationsInterface.Name:
                return NotificationsInterface.Create(PhoneNotifications.Book, writer);
            case AlarmsInterface.Name:
                return AlarmsInterface.Create(writer);
            case WifiInterface.Name:
                return WifiInterface.Create(writer);
            case MemoryInterface.Name:
                return MemoryInterface.Create();
            case ProcessesInterface.Name:
                return ProcessesInterface.Create(services.Processes, Clock, UsedMemory, CountThreads, writer);
            case StorageInterface.Name:
                return StorageInterface.Create(services.Storage, services.Packages, writer, element);
            case PackagesInterface.Name:
                return PackagesInterface.Create(services.Packages, writer, element, services.ShowFrame);
            case Wasm4Interface.Name:
                return Wasm4Interface.Create(element);
            default:
                throw new InvalidDataException($"The system has no interface named '{name}'.");
        }
    }

    /// <summary>Milliseconds since the kernel started.</summary>
    private static long Uptime()
    {
        return Environment.TickCount64;
    }

    /// <summary>The clock the processes are timed with, in milliseconds.</summary>
    private static long Clock()
    {
        return Stopwatch.GetTimestamp() * 1000 / Stopwatch.Frequency;
    }

    /// <summary>The memory in use, in bytes, as the "memory" interface has it in pages.</summary>
    private static long UsedMemory()
    {
        return (long)((MemoryDiagnostics.TotalPages - MemoryDiagnostics.FreePages) * MemoryDiagnostics.PageSizeBytes);
    }

    private static int CountThreads()
    {
        return SchedulerDiagnostics.ThreadCount;
    }
}
