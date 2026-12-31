// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;
using System.Diagnostics;
using Cosmos.Kernel.System.Diagnostics;
using Cosmos.Kernel.System.Graphics;
using Cosmos.Kernel.System.Timers;
using GlieseOS.Drivers.Machine;
using GlieseOS.Hardware;
using GlieseOS.Network;
using GlieseOS.Settings;
using GlieseOS.Shell;
using GlieseOS.Shell.Phone;
using GlieseOS.Shell.Watch;
using GlieseOS.Storage;
using GlieseOS.Timekeeping;
using Sys = Cosmos.Kernel.System;

namespace GlieseOS;

/// <summary>
/// The GlieseOS kernel, the same on a watch and on a phone. It publishes the machine's devices,
/// takes the panel, opens the storage and the settings, then starts the interface of the
/// device it runs on (<see cref="DeviceForms"/>) and runs it: a pass reads the finger and the
/// time, and a frame is drawn when something changed.
/// </summary>
public class Kernel : Sys.Kernel
{
    /// <summary>
    /// How much the memory in use may grow by before the garbage is collected without waiting for
    /// its time, in bytes. A loop that does not sleep makes hundreds of thousands of passes a
    /// second on the watch: a few bytes left at each fill its memory within a minute.
    /// </summary>
    private const ulong MostGrowth = 32 * 1024 * 1024;

    private IShell? _shell;

    public Kernel()
    {
        // The machine's devices are published before Cosmos starts the drivers, so that what
        // their drivers say shows on the panel, where the kernel's log still is at that point.
        try
        {
            MachineDevices.Publish();
        }
        catch (Exception ex)
        {
            ReportFailure("devices", ex);
        }
    }

    protected override void BeforeRun()
    {
        try
        {
            Canvas canvas = Canvas.GetFullScreen();
            DeviceForm form = DeviceForms.Of(canvas);
            Log.WriteString($"[GlieseOS] {(form == DeviceForm.Watch ? "watch" : "phone")}, panel {canvas.Width}x{canvas.Height}\n");

            IFileStore storage = SystemStorage.Open();
            SystemSettings settings = SystemSettings.Load(storage, form);
            SystemClock.Use(settings);
            WifiNetworks.Start(storage);
            _shell = form == DeviceForm.Watch
                ? WatchShell.Start(canvas, storage, settings)
                : PhoneShell.Start(canvas, storage, settings);
#if WIFI_BENCH
            Drivers.Bench.WifiBenchDriver.Report();
#endif
#if NETWORK_DIAGNOSTICS
            Diagnostics.DiagnosticsServer.Start();
#endif
            NetworkLink.Use(settings.Address);
            NetworkLink.Start();
        }
        catch (Exception ex)
        {
            // An exception that leaves BeforeRun is not caught by the base kernel.
            ReportFailure("start", ex);
        }
    }

    protected override void Run()
    {
        IShell? shell = _shell;
        if (shell is null)
        {
            Stop();
            return;
        }

        // The base kernel writes two serial lines around every Run() call, so the passes stay
        // inside one call. It ends when the kernel stops.
        bool announced = false;
        long collected = Environment.TickCount64;
        ulong freePages = MemoryDiagnostics.FreePages;
        try
        {
            while (!Stopped)
            {
                // A pass is timed without the wait that may follow it: the shell tells the
                // processes where that time went.
                long started = Stopwatch.GetTimestamp();

                // The collector otherwise runs only as the last resort of an allocation that
                // found no memory: the garbage of the frames would pile up until then. What is
                // left after one is what the processes hold.
                long now = Environment.TickCount64;
                bool hasGrown = MemoryDiagnostics.FreePages + (MostGrowth / MemoryDiagnostics.PageSizeBytes) <= freePages;
                if (shell.CanCollect && (hasGrown || now - collected >= shell.CollectPeriod))
                {
                    MemoryDiagnostics.Collect();
                    GCMemoryInfo heap = GC.GetGCMemoryInfo();
                    shell.Processes.CountMemory(heap.HeapSizeBytes - heap.FragmentedBytes);
                    collected = now;
                    freePages = MemoryDiagnostics.FreePages;
                }

                Battery.Step();
                Vibrator.Step();
                WifiNetworks.Step();
                Timekeeper.Update(SystemClock.Now);
                bool changed = shell.Update();
                if (changed)
                {
                    shell.Draw();
                }

                shell.EndPass(Stopwatch.GetTimestamp() - started);
                if (changed && !announced)
                {
                    announced = true;
                    Vibrator.Knock();
                    Log.WriteString("[GlieseOS] ready\n");
                }

                if (!changed && shell.IdleWait != 0)
                {
                    TimerManager.Wait(shell.IdleWait);
                }
            }
        }
        catch (Exception ex)
        {
            ReportFailure("frame", ex);
            Stop();
        }
    }

    private static void ReportFailure(string stage, Exception ex)
    {
        Log.WriteString("[GlieseOS] ");
        Log.WriteString(stage);
        Log.WriteString(" failed: ");
        Log.WriteString(ex.Message);
        Log.WriteString("\n");
    }
}
