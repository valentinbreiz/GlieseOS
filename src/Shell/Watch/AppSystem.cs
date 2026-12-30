using System;
using System.Collections.Generic;
using System.Diagnostics;
using Cosmos.Kernel.System.Graphics;
using GlieseOS.Apps;
using GlieseOS.Apps.Interfaces;
using GlieseOS.Hardware;
using GlieseOS.Network;
using GlieseOS.Packages;
using GlieseOS.Processes;
using GlieseOS.Settings;
using GlieseOS.Storage;
using GlieseOS.Wasm;

namespace GlieseOS.Shell.Watch;

/// <summary>
/// What GlieseOS's apps need of the watch to run on it: the engine of their modules, the
/// storage, the packages and the repository more come from, the processes. The Store is the one
/// package of the kernel's image, and the others are installed with it.
/// </summary>
internal sealed class AppSystem
{
    private const string StoreFolder = "Apps/Store";

    private readonly IWasmEngine _engine = WasmEngines.Create();
    private readonly SystemServices _services;

    public PackageManager Packages { get; }

    public ProcessTable Processes { get; } = new();

    /// <param name="storage">Where the apps' files and the installed packages are kept.</param>
    /// <param name="settings">The settings the apps read and change.</param>
    /// <param name="showFrame">Puts the screen on the panel as it is now, for a function of the system the watch waits in.</param>
    public AppSystem(Canvas canvas, IFileStore storage, SystemSettings settings, Action showFrame)
    {
        WatchDownloads network = new();
        List<AppPackage> builtIn = [AppPackage.Load(StoreFolder, new EmbeddedPackageFiles(StoreFolder))];
        Packages = new PackageManager(builtIn, storage, new PackageRepository(PackageRepository.DefaultUrl, network), _engine);
        _services = new SystemServices(Processes, MachineFactsReader.Read(canvas), settings, network, storage, Packages, showFrame);
    }

    /// <summary>Loads the module of a package's app into its host, and starts it.</summary>
    /// <param name="file">The path of the file the app opens, null for none.</param>
    /// <exception cref="Exception">The module is not valid or imports what its package does not name.</exception>
    public void Load(AppPackage package, AppHost host, string? file)
    {
        long start = Stopwatch.GetTimestamp();
        WasmModule module = package.ReadModule();
        long read = Milliseconds(ref start);
        WasmApp app = new(_engine, module, host.Screen, package.Interfaces, _services, host.Log);
        host.Module = app;
        long loaded = Milliseconds(ref start);
        app.Start();
        if (file is not null)
        {
            app.Open(file, host.Screen.OpenEvent);
        }

        AppLog.Write("GlieseOS", $"app {package.Name}: {module.Bytes.Length} bytes, read in {read} ms, loaded in {loaded} ms, started in {Milliseconds(ref start)} ms");
    }

    /// <summary>The time since then, in milliseconds. The next is counted from now.</summary>
    private static long Milliseconds(ref long start)
    {
        long now = Stopwatch.GetTimestamp();
        long milliseconds = (now - start) * 1000 / Stopwatch.Frequency;
        start = now;
        return milliseconds;
    }
}
