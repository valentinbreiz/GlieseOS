// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;
using System.Diagnostics;
using GlieseOS.Apps.Abi;
using GlieseOS.Processes;
using GlieseOS.Wasm;

namespace GlieseOS.Apps.Interfaces;

/// <summary>
/// The "processes" interface: the device's processes as a task manager shows them, and the two
/// things it does to one. A process is named by its id. The times are in milliseconds and only
/// grow: a share of the CPU is how much a process's time grew between two reads, over how much
/// the clock did. The memory is in kilobytes, and that of all the processes is what is in use.
/// </summary>
internal static class ProcessesInterface
{
    public const string Name = "processes";

    // A process as the world's record lays it in the app's memory: id, name (an address and a
    // length), app, running, cpu-time.
    private const int RecordSize = 20;
    private const int RecordAlignment = 4;
    private const int IdOffset = 0;
    private const int NameOffset = 4;
    private const int AppOffset = 12;
    private const int RunningOffset = 13;
    private const int CpuTimeOffset = 16;

    private const int BytesPerKilobyte = 1024;

    /// <param name="table">The device's processes.</param>
    /// <param name="clock">The time now in milliseconds, on the clock the processes are timed with.</param>
    /// <param name="usedMemory">The memory in use now, of the whole system, in bytes.</param>
    /// <param name="threadCount">How many threads the kernel has.</param>
    /// <param name="writer">Writes what a function returns into the app's memory.</param>
    public static WasmImports Create(ProcessTable table, Func<long> clock, Func<long> usedMemory, Func<int> threadCount, AppWriter writer)
    {
        WasmImports imports = new(AppAbi.Interface(Name));

        // clock(): the time the times of the processes are compared with.
        imports.AddFunction("clock", 0, (memory, arguments) => (int)clock());

        // all(result): the processes, the shell first, then the apps in the order they
        // started. The list's address and its count are written at "result".
        imports.AddAction("all", 1, (memory, arguments) => WriteAll(table, writer, arguments[0]));

        // memory(id): what a process holds, in kilobytes. 0 for an app that was not counted
        // yet, and for an id no process has.
        imports.AddFunction("memory", 1, (memory, arguments) => table.Find(arguments[0]) is RunningProcess process ? (int)(table.MemoryOf(process, usedMemory()) / BytesPerKilobyte) : 0);

        // end(id) and switch-to(id): 0 when done, 1 for an id no process has, 2 for a process
        // that is part of the system. An app that ends itself goes once its action returns.
        imports.AddFunction("end", 1, (memory, arguments) => (int)table.End(arguments[0]));
        imports.AddFunction("switch-to", 1, (memory, arguments) => (int)table.Show(arguments[0]));

        imports.AddFunction("thread-count", 0, (memory, arguments) => threadCount());
        return imports;
    }

    private static int WriteAll(ProcessTable table, AppWriter writer, int result)
    {
        const string Function = "processes.all";

        // The table as it is now: the app's allocator runs between two processes, and is code
        // that can end one.
        RunningProcess[] processes = new RunningProcess[table.Count];
        for (int i = 0; i < processes.Length; i++)
        {
            processes[i] = table[i];
        }

        int list = writer.Allocate(RecordAlignment, processes.Length * RecordSize, Function);
        for (int i = 0; i < processes.Length; i++)
        {
            RunningProcess process = processes[i];
            int record = list + i * RecordSize;
            writer.WriteInt32(record + IdOffset, process.Id, Function);
            writer.WriteText(record + NameOffset, process.Name, Function);
            writer.WriteBoolean(record + AppOffset, process.IsApp, Function);
            writer.WriteBoolean(record + RunningOffset, table.IsRunning(process), Function);
            writer.WriteInt32(record + CpuTimeOffset, (int)(process.CpuTicks * 1000 / Stopwatch.Frequency), Function);
        }

        writer.WriteList(result, list, processes.Length, Function);
        return 0;
    }
}
