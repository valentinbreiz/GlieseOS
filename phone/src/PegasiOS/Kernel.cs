// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;
using System.Diagnostics;
using Aura.UI;
using Cosmos.Kernel.System.Diagnostics;
using Cosmos.Kernel.System.Graphics;
using Cosmos.Kernel.System.Input;
using Cosmos.Kernel.System.Timers;
using PegasiOS.Hardware;
using PegasiOS.Network;
using PegasiOS.Packages;
using PegasiOS.Settings;
using PegasiOS.Shell;
using PegasiOS.Storage;
using PegasiOS.Wasm;
using Sys = Cosmos.Kernel.System;

namespace PegasiOS;

/// <summary>
/// The PegasiOS kernel. Takes the phone panel, starts the UI kit on it and runs the shell:
/// one pass reads the pointer and the keys, and a frame is drawn when something changed.
/// </summary>
public class Kernel : Sys.Kernel
{
    /// <summary>How long the loop sleeps when a pass had nothing to draw.</summary>
    private const uint IdleWaitMs = 10;

    /// <summary>
    /// How often the loop asks for a collection. The collector otherwise runs only as the last
    /// resort of an allocation that found no memory: the loop collects on a period instead, so
    /// the garbage of the frames does not pile up until then.
    /// </summary>
    private const long CollectPeriodMs = 2000;

    private PhoneShell? _shell;

    protected override void BeforeRun()
    {
        try
        {
            Canvas canvas = Canvas.GetFullScreen();

            // The pointer stands in for the finger: it moves over the panel, nowhere else.
            MouseManager.SetScreenSize(canvas.Width, canvas.Height);
            MouseManager.SetPosition(canvas.Width / 2, canvas.Height / 2);

            // The kit starts with its own skin, which its desktop components keep. Its touch
            // components and the shell's own take their frames from the shell's skin, and every
            // component draws its text in the shell's font.
            Gui.Initialize(canvas, ShellFont.Load());
            ShellSkin.Load();

            // The apps: the ones of the image, and the ones installed on the phone's storage.
            // More come from the online repository, which nothing reaches before an app asks.
            PhoneStorage storage = PhoneStorage.Open();

            // The settings the storage keeps: the network takes an address set by hand at
            // once, and the shell takes the rest as it starts.
            PhoneSettings settings = PhoneSettings.Load(storage);
            PhoneNetwork network = new();
            network.UseAddress(settings.Address);

            PackageRepository repository = new(PackageRepository.DefaultUrl, network);
            PackageManager packages = new(BuiltInPackages.Load(), storage, repository, WasmEngines.Create());
            _shell = new PhoneShell(canvas, PhoneFactsReader.Read(canvas), settings, network, storage, packages);

            Log.WriteString("[PegasiOS] panel ");
            Log.WriteNumber(canvas.Width);
            Log.WriteString("x");
            Log.WriteNumber(canvas.Height);
            Log.WriteString("\n");
        }
        catch (Exception ex)
        {
            // An exception that leaves BeforeRun is not caught by the base kernel.
            ReportFailure("start", ex);
        }
    }

    protected override void Run()
    {
        PhoneShell? shell = _shell;
        if (shell is null)
        {
            Stop();
            return;
        }

        // The base kernel writes two serial lines around every Run() call, so
        // the frame loop stays inside one call. It ends when the kernel stops.
        bool announced = false;
        long lastCollect = Environment.TickCount64;
        try
        {
            while (!Stopped)
            {
                // A pass is timed without the wait that may follow it: the shell tells the
                // phone's processes where that time went.
                long passStart = Stopwatch.GetTimestamp();

                long now = Environment.TickCount64;
                if (now - lastCollect >= CollectPeriodMs)
                {
                    MemoryDiagnostics.Collect();
                    lastCollect = now;
                }

                // The clock's time is UTC: the shell puts it in the phone's time zone.
                if (!shell.Update(DateTime.UtcNow))
                {
                    shell.EndPass(Stopwatch.GetTimestamp() - passStart);
                    TimerManager.Wait(IdleWaitMs);
                    continue;
                }

                shell.Draw();
                shell.EndPass(Stopwatch.GetTimestamp() - passStart);

                if (!announced)
                {
                    announced = true;
                    Log.WriteString("[PegasiOS] ready\n");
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
        Log.WriteString("[PegasiOS] ");
        Log.WriteString(stage);
        Log.WriteString(" failed: ");
        Log.WriteString(ex.Message);
        Log.WriteString("\n");
    }
}
