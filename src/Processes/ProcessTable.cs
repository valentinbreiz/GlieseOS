// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;
using System.Collections.Generic;

namespace GlieseOS.Processes;

/// <summary>
/// The processes of the device: the shell, first and always there, then each app whose module
/// is loaded, in the order they started. The kernel's loop tells the table where its time
/// went: what it spent in the app on the screen (its code, its components, the drawing of its
/// screen) is that app's, the rest of a pass is the shell's (putting the frame on the panel,
/// collecting memory, the shell's own screens), and the time it waited is nobody's. Memory is
/// told apart the same way: what the heap grows by while an app is shown is that app's.
/// </summary>
internal sealed class ProcessTable
{
    /// <summary>
    /// How many collections an app that ended gives its memory back in: what it leaves to
    /// finalize goes at the second.
    /// </summary>
    private const int CountsToSettle = 2;

    private readonly List<RunningProcess> _processes = [];
    private int _nextId = 1;

    /// <summary>What the foreground app was charged since the last pass ended.</summary>
    private long _appTicksThisPass;

    /// <summary>What the heap held when it was last counted, in bytes.</summary>
    private long _heapBytes;

    /// <summary>What the apps that ended since then had been counted.</summary>
    private long _endedBytes;

    /// <summary>The counts left in which what the heap does is not the app's that is shown.</summary>
    private int _settling;

    /// <summary>The app that was shown at the last count, null for none.</summary>
    private RunningProcess? _counted;

    /// <summary>The shell's own process. It cannot be ended.</summary>
    public RunningProcess Shell { get; }

    /// <summary>
    /// The app whose screen is shown, null while the screen shown is one of the shell's. It is
    /// the only app that runs: the others wait where they were.
    /// </summary>
    public RunningProcess? Foreground { get; set; }

    /// <summary>
    /// Whether the heap is to be counted without waiting: an app was opened, left or ended, and
    /// what that took or gave back would be another's if one came before the count.
    /// </summary>
    public bool IsCountDue => _settling > 0 || !ReferenceEquals(Foreground, _counted);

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
    /// <param name="setAside">The memory the app has that was set aside (<see cref="SetAside"/>), in bytes.</param>
    public RunningProcess Start(string name, Action end, Action show, long setAside = 0)
    {
        return Add(name, true, end, show, setAside);
    }

    /// <summary>Takes a process that ended off the list. Its owner calls it, once the process is unloaded.</summary>
    public void Remove(RunningProcess process)
    {
        if (_processes.Remove(process))
        {
            _endedBytes += process.MemoryBytes;
            Settle();
        }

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

    /// <summary>
    /// Counts the memory of the app shown. The other apps wait, so what the heap grew by since
    /// it was last counted is that app's: its module, what the engine makes of it, its own
    /// memory, what its screen is drawn with.
    /// </summary>
    /// <param name="heapBytes">What the heap holds right after a collection: no garbage is counted.</param>
    public void CountMemory(long heapBytes)
    {
        long grown = heapBytes - _heapBytes;
        if (Foreground is not null && !ReferenceEquals(Foreground, _counted))
        {
            // Opened since, maybe in the place of one that ended.
            long before = Foreground.MemoryBytes == 0 ? Foreground.SetAsideBytes : Foreground.MemoryBytes;
            Foreground.MemoryBytes = Math.Max(0, before + grown + _endedBytes);
            _settling = 0;
        }
        else if (_settling > 0)
        {
            // What the heap gives back is the ended app's, not that of the one that ended it.
            _settling--;
        }
        else
        {
            Foreground?.MemoryBytes = Math.Max(0, Foreground.MemoryBytes + grown);
        }

        _heapBytes = heapBytes;
        _endedBytes = 0;
        _counted = Foreground;
    }

    /// <summary>
    /// The system took memory of its own while an app is shown, or gave some back, as it does
    /// for another wallpaper: the heap is counted without waiting, and that is not the app's.
    /// </summary>
    public void Settle()
    {
        _settling = CountsToSettle;
    }

    /// <summary>
    /// The heap was given that much, or gave it back when it is under 0, that is not to be
    /// counted as the app shown: the picture of a phone's screen, which stays when its app ends.
    /// </summary>
    public void SetAside(long bytes)
    {
        _heapBytes += bytes;
    }

    /// <summary>The memory of a process, in bytes: what an app was counted, and for the shell what is in use and no app holds.</summary>
    /// <param name="usedBytes">The memory in use, of the whole system.</param>
    public long MemoryOf(RunningProcess process, long usedBytes)
    {
        if (process.IsApp)
        {
            return process.MemoryBytes;
        }

        long rest = usedBytes;
        for (int i = 0; i < _processes.Count; i++)
        {
            rest -= _processes[i].MemoryBytes;
        }

        return Math.Max(0, rest);
    }

    private RunningProcess Add(string name, bool isApp, Action? end, Action? show, long setAside = 0)
    {
        RunningProcess process = new(_nextId++, name, isApp, end, show)
        {
            SetAsideBytes = setAside
        };
        _processes.Add(process);
        return process;
    }
}
