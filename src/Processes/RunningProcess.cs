// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;

namespace GlieseOS.Processes;

/// <summary>
/// Something the device runs, as the Task Manager lists it: an app whose module is loaded, or
/// the shell itself. Every process runs on the kernel's one loop, which counts the time it
/// spends in each.
/// </summary>
internal sealed class RunningProcess
{
    /// <summary>The number a process is asked for by. Never given twice.</summary>
    public int Id { get; }

    /// <summary>What the process is called: an app's title.</summary>
    public string Name { get; }

    /// <summary>True for an app, which has a screen and can be ended. False for the shell.</summary>
    public bool IsApp { get; }

    /// <summary>The time the loop spent in the process since it started, in Stopwatch ticks. It only grows.</summary>
    public long CpuTicks { get; internal set; }

    /// <summary>
    /// What the app holds of the kernel's heap, in bytes, as it was last counted
    /// (<see cref="ProcessTable.CountMemory"/>). 0 until it is, and for the shell, whose memory
    /// is what no app holds.
    /// </summary>
    public long MemoryBytes { get; internal set; }

    /// <summary>The memory it has that the heap's growth does not tell (<see cref="ProcessTable.SetAside"/>), in bytes.</summary>
    internal long SetAsideBytes { get; init; }

    /// <summary>Ends the process. Null for the shell, which runs as long as the kernel.</summary>
    internal Action? End { get; }

    /// <summary>Shows the process's screen. Null for the shell.</summary>
    internal Action? Show { get; }

    internal RunningProcess(int id, string name, bool isApp, Action? end, Action? show)
    {
        Id = id;
        Name = name;
        IsApp = isApp;
        End = end;
        Show = show;
    }
}
