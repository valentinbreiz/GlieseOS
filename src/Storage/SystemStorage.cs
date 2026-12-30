// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

namespace GlieseOS.Storage;

/// <summary>The storage of the device: its disk, or its memory when the kernel found no disk.</summary>
internal static class SystemStorage
{
    /// <summary>
    /// Opens it. Files kept in memory last until the device restarts: it is what a watch has
    /// while the kernel has no driver for its disk.
    /// </summary>
    public static IFileStore Open()
    {
        DiskStore disk = DiskStore.Open();
        return disk.State == StorageState.NoDisk ? new MemoryStore() : disk;
    }
}
