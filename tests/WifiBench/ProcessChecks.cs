using System;
using GlieseOS.Processes;
using TaskManager;

namespace GlieseOS.Tests;

/// <summary>The memory of each process, as the heap goes from one collection to the next, and how the Task Manager writes it.</summary>
internal static class ProcessChecks
{
    private const long Kilobyte = 1024;
    private const long Picture = 3634;

    private static ProcessTable s_table = new();
    private static long s_heap;

    public static void Run()
    {
        Check.Case("The memory of the processes");
        s_table = new ProcessTable();
        s_heap = 0;
        Collect(15000);
        Holds("the shell has it all", 24000, 24000);
        Check.That(!s_table.IsCountDue, "nothing to count at once while nothing is opened");

        RunningProcess about = Open("About", Picture);
        Check.That(s_table.IsCountDue && s_table.MemoryOf(about, 0) == 0, "an app just opened is to be counted at once, and has no figure yet");
        Collect(8700);
        Holds("what the heap grew by is the app's", 33000, 33000 - 8700, 8700);
        Collect(300);
        Holds("and what it grows by while the app is shown", 33300, 33300 - 9000, 9000);
        Collect(-1000);
        Holds("or gives back", 33300, 33300 - 8000, 8000);

        s_table.Foreground = null;
        Check.That(s_table.IsCountDue, "an app left is counted at once");
        Collect(0);
        Collect(500);
        Holds("what the shell takes is not the app's", 33800, 33800 - 8000, 8000);

        // The Task Manager ends About, which gives its memory back in two collections and leaves its picture.
        RunningProcess tasks = Open("Tasks", Picture);
        Collect(9400);
        Holds("two apps", 45000, 45000 - 17400, 8000, 9400);
        s_table.Remove(about);
        Check.That(s_table.IsCountDue, "an app ended is counted at once");
        Collect(-2700);
        Check.That(s_table.IsCountDue, "and once more: some of it goes at the second collection");
        Collect(-1600);
        Holds("what an app that ended gives back is not taken from the one that ended it", 40000, 40000 - 9400, 9400);
        Check.That(!s_table.IsCountDue, "then no more");
        Collect(100);
        Holds("which is counted again after", 40100, 40100 - 9500, 9500);

        // Another wallpaper, which the shell reads while the app that chose it is shown.
        s_table.Settle();
        Check.That(s_table.IsCountDue, "what the system takes is counted at once");
        Collect(7000);
        Collect(0);
        Holds("and is not the app's", 47100, 47100 - 9500, 9500);

        // A phone's screen keeps its picture: opened again, the app has it without the heap growing for it.
        s_table.Foreground = null;
        Collect(0);
        about = Open("About", Picture, true);
        Collect(8000 - Picture);
        Holds("an app opened again has the figure it had", 48100, 48100 - 17500, 9500, 8000);

        // A watch opens an app in the place of another, between two collections.
        s_table = new ProcessTable();
        s_heap = 0;
        Collect(12000);
        RunningProcess files = Open("Files", 0);
        Collect(7000);
        s_table.Remove(files);
        Open("Text Editor", 0);
        Collect(5000 - 7000);
        Holds("an app opened in the place of another", 20000, 15000, 5000);
        Check.That(s_table.MemoryOf(s_table.Shell, 1000 * Kilobyte) == 0, "the shell never has less than nothing");

        Check.Case("A size in megabytes");
        (uint Kilobytes, string Text)[] sizes = [(1, "0.0 MB"), (52, "0.1 MB"), (1024, "1.0 MB"), (9396, "9.2 MB"), (10188, "9.9 MB"), (10189, "10 MB"), (10499, "10 MB"), (11886, "12 MB"), (44022, "43 MB"), (4_000_000, "3906 MB")];
        foreach ((uint kilobytes, string text) in sizes)
        {
            Check.That(TextFormats.Megabytes(kilobytes) == text, $"{kilobytes} KB is {text}, and not {TextFormats.Megabytes(kilobytes)}");
        }
    }

    /// <summary>Opens an app as a shell does. The picture of its screen is set aside when it is made, the first time.</summary>
    private static RunningProcess Open(string name, long picture, bool again = false)
    {
        if (!again)
        {
            s_table.SetAside(picture * Kilobyte);
        }

        RunningProcess process = s_table.Start(name, () => { }, () => { }, picture * Kilobyte);
        s_table.Foreground = process;
        return process;
    }

    /// <summary>The heap after a collection, which grew by that many kilobytes since the one before.</summary>
    private static void Collect(long grown)
    {
        s_heap += grown;
        s_table.CountMemory(s_heap * Kilobyte);
    }

    /// <summary>The memory of the shell, then of each app, in kilobytes, of what is in use.</summary>
    private static void Holds(string what, long used, params long[] expected)
    {
        long[] held = new long[s_table.Count];
        long sum = 0;
        for (int i = 0; i < held.Length; i++)
        {
            held[i] = s_table.MemoryOf(s_table[i], used * Kilobyte) / Kilobyte;
            sum += held[i];
        }

        Check.That(held.AsSpan().SequenceEqual(expected) && sum == used, $"{what}: {string.Join(", ", held)} of {used}");
    }
}
