// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System.Collections.Generic;
using GlieseOS.Sdk;

namespace TaskManager;

/// <summary>
/// Task Manager: the phone's processes, their share of the CPU and the memory each holds, its
/// memory and its up time. It ends an app, or shows one. The screen is TaskManager.xml; this class fills it,
/// once a second, and answers its buttons.
/// <para>
/// The system gives times that only grow: a share of the CPU is how much a process's time
/// grew since the previous sample, over how much the clock did.
/// </para>
/// </summary>
internal static class Program
{
    private const int RefreshMilliseconds = 1000;

    /// <summary>Shares are measured over this long at least: over less, one call weighs too much.</summary>
    private const uint ShortestSampleMilliseconds = 250;

    /// <summary>The rows of the list, in their order: the apps, then the system's processes.</summary>
    private static readonly List<ProcessRow> s_rows = [];

    /// <summary>The last sample the shares were measured at: each process's time and share then.</summary>
    private static readonly List<ProcessSample> s_samples = [];

    // The elements of the layout.
    private static Element s_cpu;
    private static Element s_memory;
    private static Element s_uptime;
    private static Element s_threads;
    private static Element s_collections;
    private static Element s_list;
    private static Element s_status;

    private static bool s_sampled;
    private static uint s_sampleClock;

    /// <summary>How many processes the log was last told of.</summary>
    private static int s_loggedCount;

    /// <summary>What the system calls once, when the app is loaded.</summary>
    public static void Start()
    {
        s_cpu = App.Find("cpu");
        s_memory = App.Find("memory");
        s_uptime = App.Find("uptime");
        s_threads = App.Find("threads");
        s_collections = App.Find("collections");
        s_list = App.Find("processes");
        s_status = App.Find("status");

        s_status.SetText("Tap a process to select it.");
        App.On("select", OnSelect);
        App.On("endTask", OnEndTask);
        App.On("switchTo", OnSwitchTo);
        Refresh();
        App.Every(RefreshMilliseconds, Refresh);
    }

    private static void OnSelect()
    {
        ProcessRow? row = SelectedRow();
        if (row is null)
        {
            return;
        }

        s_status.SetText(row.Process.App ? $"{row.Process.Name} selected." : $"{row.Process.Name} is part of the system.");
    }

    private static void OnEndTask()
    {
        ProcessRow? row = SelectedRow();
        if (row is null)
        {
            s_status.SetText("Select an app in the list first.");
            return;
        }

        string name = row.Process.Name;
        App.Log($"end {name}");
        switch (Processes.End(row.Process.Id))
        {
            case RequestResult.Done:
                s_status.SetText($"{name} ended.");
                break;
            case RequestResult.PartOfSystem:
                s_status.SetText($"{name} runs as long as the phone.");
                return;
            default:
                s_status.SetText($"{name} is already gone.");
                break;
        }

        // The list without it, now and not at the next second.
        Refresh();
    }

    private static void OnSwitchTo()
    {
        ProcessRow? row = SelectedRow();
        if (row is null)
        {
            s_status.SetText("Select an app in the list first.");
            return;
        }

        string name = row.Process.Name;
        App.Log($"switch to {name}");
        switch (Processes.SwitchTo(row.Process.Id))
        {
            case RequestResult.Done:
                break;
            case RequestResult.PartOfSystem:
                s_status.SetText($"{name} has no screen.");
                break;
            default:
                s_status.SetText($"{name} is already gone.");
                Refresh();
                break;
        }
    }

    private static void Refresh()
    {
        ProcessRow? selected = SelectedRow();
        int selectedId = selected is null ? 0 : selected.Process.Id;
        ReadProcesses();
        ShowList(selectedId);
        ShowFigures();
    }

    /// <summary>Reads the processes into the rows: the apps, then the others.</summary>
    private static void ReadProcesses()
    {
        // A refresh right after another (a button's) reads the list again and keeps the shares.
        uint clock = Processes.Clock;
        uint elapsed = clock - s_sampleClock;
        bool measure = !s_sampled || elapsed >= ShortestSampleMilliseconds;
        if (!measure)
        {
            elapsed = 0;
        }

        Process[] processes = Processes.All();
        s_rows.Clear();
        AddRows(processes, true, elapsed);
        AddRows(processes, false, elapsed);

        if (s_rows.Count != s_loggedCount)
        {
            // A process started or ended: worth a line in the log.
            App.Log($"{s_rows.Count} processes");
            s_loggedCount = s_rows.Count;
        }

        if (!measure)
        {
            return;
        }

        s_samples.Clear();
        foreach (ProcessRow row in s_rows)
        {
            s_samples.Add(new ProcessSample(row.Process.Id, row.Process.CpuTime, row.Share));
        }

        s_sampled = true;
        s_sampleClock = clock;
    }

    private static void AddRows(Process[] processes, bool apps, uint elapsed)
    {
        foreach (Process process in processes)
        {
            if (process.App == apps)
            {
                s_rows.Add(new ProcessRow(process, ShareOf(process, elapsed), Processes.MemoryOf(process.Id)));
            }
        }
    }

    /// <summary>
    /// A process's share of the CPU: how much its time grew since the last sample, over the time
    /// elapsed. With no time elapsed to measure over, the share it had at that sample. -1 for a
    /// process the last sample did not have.
    /// </summary>
    private static int ShareOf(Process process, uint elapsed)
    {
        foreach (ProcessSample sample in s_samples)
        {
            if (sample.Id != process.Id)
            {
                continue;
            }

            if (elapsed == 0)
            {
                return sample.Share;
            }

            uint share = (process.CpuTime - sample.CpuTime) * 1000 / elapsed;
            return share > 1000 ? 1000 : (int)share;
        }

        return -1;
    }

    /// <summary>The row selected in the list, or null for none.</summary>
    private static ProcessRow? SelectedRow()
    {
        int index = s_list.SelectedIndex;
        return index >= 0 && index < s_rows.Count ? s_rows[index] : null;
    }

    /// <summary>The list from the rows. The process that was selected stays selected.</summary>
    private static void ShowList(int selectedId)
    {
        List<string> items = [];
        int selected = -1;
        foreach (ProcessRow row in s_rows)
        {
            Process process = row.Process;
            if (process.Id == selectedId)
            {
                selected = items.Count;
            }

            // What is not measured yet is left out, and so is the share of an app that waits: it
            // takes none, and the longest names need the room.
            string state = process.Running ? "Running" : "Suspended";
            string share = process.Running && row.Share >= 0 ? $"  {TextFormats.Percent((uint)row.Share)}" : string.Empty;
            string memory = row.Memory > 0 ? $"  {TextFormats.Megabytes(row.Memory)}" : string.Empty;
            items.Add($"{process.Name}\t{state}{share}{memory}  {TextFormats.Clock(process.CpuTime / 1000)}");
        }

        s_list.SetItems(items);
        if (selected >= 0)
        {
            s_list.SelectedIndex = selected;
        }
    }

    /// <summary>The figures of the card.</summary>
    private static void ShowFigures()
    {
        // Every process runs on the one loop: their shares make the CPU's.
        int cpu = -1;
        foreach (ProcessRow row in s_rows)
        {
            if (row.Share >= 0)
            {
                cpu = (cpu < 0 ? 0 : cpu) + row.Share;
            }
        }

        s_cpu.SetText(cpu < 0 ? "" : TextFormats.Percent(cpu > 1000 ? 1000 : (uint)cpu));

        // In kilobytes first: the bytes of a few gigabytes do not fit 32 bits.
        uint total = Memory.TotalPages;
        uint used = total - Memory.FreePages;
        uint pageKilobytes = Memory.PageSize / 1024;
        s_memory.SetText($"{used * pageKilobytes / 1024} MB of {total * pageKilobytes / 1024} MB");

        s_uptime.SetText(TextFormats.Clock(Phone.Uptime / 1000));
        s_threads.SetText($"{Processes.ThreadCount}");
        s_collections.SetText($"{Memory.Collections}");
    }
}
