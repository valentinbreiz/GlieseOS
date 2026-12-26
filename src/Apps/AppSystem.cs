using System;
using System.Collections.Generic;
using System.Diagnostics;
using Cosmos.Kernel.System.Graphics;
using GlieseOS.Layout;
using GlieseOS.Runtime.Apps;
using GlieseOS.Runtime.Apps.Interfaces;
using GlieseOS.Runtime.Hardware;
using GlieseOS.Runtime.Network;
using GlieseOS.Runtime.Packages;
using GlieseOS.Runtime.Processes;
using GlieseOS.Runtime.Storage;
using GlieseOS.Runtime.Wasm;

namespace GlieseOS.Apps;

/// <summary>
/// What PegasiOS's apps need of the watch to run on it: the engine of their modules, the
/// storage, the packages and the repository more come from, the processes. The Store is the one
/// package of the kernel's image, and the others are installed with it.
/// </summary>
internal sealed class AppSystem
{
    private const string StoreFolder = "Apps/Store";

    private readonly IWasmEngine _engine = WasmEngines.Create();
    private readonly PhoneServices _services;

    public PackageManager Packages { get; }

    public ProcessTable Processes { get; } = new();

    /// <param name="showFrame">Puts the screen on the panel as it is now, for a function of the system the watch waits in.</param>
    public AppSystem(Canvas canvas, Action showFrame)
    {
        WatchDownloads network = new();
        MemoryStore storage = new();
        List<AppPackage> builtIn = [AppPackage.Load(StoreFolder, new EmbeddedPackageFiles(StoreFolder, _engine))];
        Packages = new PackageManager(builtIn, storage, new PackageRepository(PackageRepository.DefaultUrl, network), _engine);
        _services = new PhoneServices(Processes, PhoneFactsReader.Read(canvas), network, storage, Packages, showFrame);
    }

    /// <summary>Loads the app of a package into its host, and starts it.</summary>
    /// <param name="file">The path of the file the app opens, null for none.</param>
    /// <exception cref="Exception">The layout is wrong or has an element the watch does not draw, or the module is not valid or imports what its package does not name.</exception>
    public void Load(AppPackage package, AppHost host, string? file)
    {
        long start = Stopwatch.GetTimestamp();
        WatchLayout.Build(package.Layout, package.ReadLayout(), host);
        WasmModule module = package.ReadModule();
        long read = Milliseconds(ref start);
        WasmApp app = new(_engine, module, host, package.Interfaces, _services, host.Log);
        host.Module = app;
        long loaded = Milliseconds(ref start);
        app.Start();
        if (file is not null)
        {
            app.Open(file, host.OnOpen);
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
