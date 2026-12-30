using System;
using System.Diagnostics;
using System.IO;
using Aura.UI.Touch.Layout;
using Cosmos.Kernel.System.Diagnostics;
using GlieseOS.Runtime.Apps.Abi;
using GlieseOS.Runtime.Wasm;

namespace GlieseOS.Runtime.Apps.Interfaces;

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
    /// <param name="services">What of the phone the interfaces work on.</param>
    /// <param name="writer">Writes what a function returns into the app's memory.</param>
    /// <param name="element">
    /// The element the app has that number for, from the function the app called: it throws a
    /// <see cref="WasmException"/> for a number the app was never given.
    /// </param>
    /// <exception cref="InvalidDataException">The system has no interface of that name.</exception>
    public static WasmImports Create(string name, PhoneServices services, AppWriter writer, Func<int, string, LayoutElement> element)
    {
        switch (name)
        {
            case SystemInterface.Name:
                return SystemInterface.Create(services.Facts, services.Network, Uptime, () => WatchClock.Now, writer);
            case MemoryInterface.Name:
                return MemoryInterface.Create();
            case ProcessesInterface.Name:
                return ProcessesInterface.Create(services.Processes, Clock, CountThreads, writer);
            case StorageInterface.Name:
                return StorageInterface.Create(services.Storage, services.Packages, writer, element);
            case PackagesInterface.Name:
                return PackagesInterface.Create(services.Packages, writer, element, services.ShowFrame);
            default:
                throw new InvalidDataException($"The system has no interface named '{name}'.");
        }
    }

    /// <summary>
    /// Whether the watch has an interface of that name. It has PegasiOS's but two: "wasm4", the
    /// console the phone's games run in, and "settings", as Settings is part of the watch. A
    /// package that asks for one of them is not offered.
    /// </summary>
    public static bool Has(string name)
    {
        return name is SystemInterface.Name or MemoryInterface.Name or ProcessesInterface.Name or StorageInterface.Name or PackagesInterface.Name;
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

    private static int CountThreads()
    {
        return SchedulerDiagnostics.ThreadCount;
    }
}
