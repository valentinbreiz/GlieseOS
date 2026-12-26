using System;
using System.Collections.Generic;
using GlieseOS.Runtime.Storage;

namespace GlieseOS.Tests;

/// <summary>The apps' storage in memory: what each request answers, and what the files may take together.</summary>
internal static class StoreChecks
{
    private const int Megabyte = 1024 * 1024;

    public static void Run()
    {
        Check.Case("The apps' storage");
        MemoryStore store = new();
        Check.That(store.State == StorageState.Ready && store.SetUp() == FileResult.NotReady, "it is ready, and has nothing to set up");
        Check.That(Names(store, "/") == "Documents Downloads Music Pictures Videos", "its folders at the start");
        Check.That(store.CreateFolder("/Apps") == FileResult.Done && store.CreateFolder("/apps") == FileResult.AlreadyExists, "a folder is made once, whatever the capitals");
        Check.That(store.CreateFolder("/None/Below") == FileResult.NotFound, "no folder under one that is not there");
        foreach (string name in (string[])["a:b", "a*", "end.", " start", "end ", "what?"])
        {
            Check.That(store.CreateFolder($"/{name}") == FileResult.BadPath && store.WriteFile($"/{name}", [1]) == FileResult.BadPath && store.Rename("/Apps", name) == FileResult.BadPath, $"'{name}' is refused");
        }

        byte[] written = [1, 2, 3];
        Check.That(store.WriteFile("/Apps/One.pkg", written) == FileResult.Done, "a file is written");
        written[0] = 9;
        Check.That(store.ReadFile("/Apps/one.PKG", 3, out byte[] read) == FileResult.Done && read is [1, 2, 3], "and read as it was then");
        read[1] = 9;
        Check.That(store.ReadFile("/Apps/One.pkg", 3, out read) == FileResult.Done && read is [1, 2, 3], "what a reader changes is its own");
        Check.That(store.ReadFile("/Apps/One.pkg", 2, out read) == FileResult.TooLarge && read.Length == 0, "a file larger than its reader takes is not read");
        Check.That(store.ReadFile("/Apps", 9, out _) == FileResult.NotFound && store.WriteFile("/Apps", [1]) == FileResult.AlreadyExists, "a folder is no file");
        Check.That(store.WriteFile("/Apps/One.pkg/Two", [1]) == FileResult.NotFound && !store.TryStat("/Apps/One.pkg/Two", out _), "a file holds no file");
        Check.That(store.TryStat("/Apps/One.pkg", out FileEntry? entry) && entry.Size == 3 && store.TryStat("/", out _), "its size, and the root");

        Check.That(store.Rename("/Apps/One.pkg", "ONE.pkg") == FileResult.Done && Names(store, "/Apps") == "ONE.pkg", "a name takes other capitals");
        store.WriteFile("/Apps/Two.pkg", [4]);
        Check.That(store.Rename("/Apps/Two.pkg", "one.pkg") == FileResult.AlreadyExists && store.Rename("/Apps/Three.pkg", "Four.pkg") == FileResult.NotFound, "a name that is taken, and a file that is not there");
        Check.That(store.Rename("/", "Root") == FileResult.BadPath && store.Delete("/") == FileResult.BadPath, "the root stays");
        Check.That(store.Delete("/Apps/Two.pkg") == FileResult.Done && store.Delete("/Apps/Two.pkg") == FileResult.NotFound && Names(store, "/Apps") == "ONE.pkg", "a file is deleted once");
        Check.That(store.Delete("/Apps") == FileResult.Done && !store.TryStat("/Apps/ONE.pkg", out _), "a folder goes with what it holds");

        Check.Case("What the apps' files take together");
        store = new MemoryStore();
        byte[] half = new byte[MemoryStore.MaxMegabytes * Megabyte / 2];
        Check.That(store.WriteFile("/Music/a", half) == FileResult.Done && store.WriteFile("/Music/b", half) == FileResult.Done, "as much as there is room for");
        Check.That(store.WriteFile("/c", [1]) == FileResult.Failed && !store.TryStat("/c", out _), "and not a byte more");
        Check.That(store.WriteFile("/Music/a", half) == FileResult.Done, "a file takes the place of the one before");
        Check.That(store.WriteFile("/Music/a", [1]) == FileResult.Done && store.WriteFile("/c", new byte[half.Length - 1]) == FileResult.Done && store.WriteFile("/d", [1]) == FileResult.Failed, "a smaller one gives room back");
        Check.That(store.Delete("/Music") == FileResult.Done && store.WriteFile("/d", half) == FileResult.Done, "so does a folder that is deleted");
    }

    private static string Names(MemoryStore store, string path)
    {
        List<FileEntry> entries = [];
        store.ReadFolder(path, entries);
        List<string> names = [];
        foreach (FileEntry entry in entries)
        {
            names.Add(entry.Name);
        }

        return string.Join(' ', names);
    }
}
