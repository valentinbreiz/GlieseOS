// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;
using System.Collections.Generic;

namespace GlieseOS.Processes;

/// <summary>
/// The processes of the device: the shell, first and always there, then each app whose module
/// is loaded, in the order they started. The kernel's loop tells the table where its time
/// went: what it spent in the app on the screen (its code, its components, the drawing of its
/// screen) is that app's, the rest of a pass is the shell's (putting the frame on the panel,
/// collecting memory, the shell's own screens), and the time it waited is nobody's.
/// </summary>
internal sealed class ProcessTable
{
    private readonly List<RunningProcess> _processes = [];
    private int _nextId = 1;

    /// <summary>What the foreground app was charged since the last pass ended.</summary>
    private long _appTicksThisPass;

    /// <summary>The shell's own process. It cannot be ended.</summary>
    public RunningProcess Shell { get; }

    /// <summary>
    /// The app whose screen is shown, null while the screen shown is one of the shell's. It is
    /// the only app that runs: the others wait where they were.
    /// </summary>
    public RunningProcess? Foreground { get; set; }

    public int Count => _processes.Count;

    public RunningProcess this[int index] => _processes[index];

    public ProcessTable()
    {
        Shell = Add("Shell", false, null, null);
    }

    /// <summary>Lists an app that just loaded.</summary>
    /// <param name="name">What the app is called.</param>
    /// <param name="end">Unloads the app. Called when another process asks for its end.</param>
    /// <param name="show">Brings the app's screen to the front.</param>
    public RunningProcess Start(string name, Action end, Action show)
    {
        return Add(name, true, end, show);
    }

    /// <summary>Takes a process that ended off the list. Its owner calls it, once the process is unloaded.</summary>
    public void Remove(RunningProcess process)
    {
        _processes.Remove(process);
        if (ReferenceEquals(process, Foreground))
        {
            Foreground = null;
        }
    }

    /// <summary>The process of that id, null when there is none.</summary>
    public RunningProcess? Find(int id)
    {
        for (int i = 0; i < _processes.Count; i++)
        {
            if (_processes[i].Id == id)
            {
                return _processes[i];
            }
        }

        return null;
    }

    /// <summary>Whether a process runs now: the shell always, an app while its screen is the one shown.</summary>
    public bool IsRunning(RunningProcess process)
    {
        return !process.IsApp || ReferenceEquals(process, Foreground);
    }

    /// <summary>Asks a process to end.</summary>
    public ProcessRequestResult End(int id)
    {
        RunningProcess? process = Find(id);
        if (process is null)
        {
            return ProcessRequestResult.NotFound;
        }

        if (process.End is null)
        {
            return ProcessRequestResult.PartOfSystem;
        }

        process.End();
        return ProcessRequestResult.Done;
    }

    /// <summary>Asks for a process's screen to be shown.</summary>
    public ProcessRequestResult Show(int id)
    {
        RunningProcess? process = Find(id);
        if (process is null)
        {
            return ProcessRequestResult.NotFound;
        }

        if (process.Show is null)
        {
            return ProcessRequestResult.PartOfSystem;
        }

        process.Show();
        return ProcessRequestResult.Done;
    }

    /// <summary>Counts time the loop spent in the foreground app. Nothing when no app is shown.</summary>
    public void ChargeForeground(long ticks)
    {
        RunningProcess? foreground = Foreground;
        if (foreground is null || ticks <= 0)
        {
            return;
        }

        foreground.CpuTicks += ticks;
        _appTicksThisPass += ticks;
    }

    /// <summary>Ends a pass of the loop: what it took and no app was charged is the shell's.</summary>
    /// <param name="busyTicks">How long the pass took, without the time the loop waited.</param>
    public void EndPass(long busyTicks)
    {
        Shell.CpuTicks += Math.Max(0, busyTicks - _appTicksThisPass);
        _appTicksThisPass = 0;
    }

    private RunningProcess Add(string name, bool isApp, Action? end, Action? show)
    {
        RunningProcess process = new(_nextId++, name, isApp, end, show);
        _processes.Add(process);
        return process;
    }
}
