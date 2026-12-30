// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

namespace PegasiOS.Sdk;

/// <summary>
/// The phone's memory, in figures: the "memory" interface. An app has it when its package.xml
/// asks, with &lt;Uses interface="memory" /&gt;; without it, the app is not loaded.
/// </summary>
public static class Memory
{
    /// <summary>The pages of the system's allocator.</summary>
    public static uint TotalPages => MemoryImports.TotalPages();

    /// <summary>How many of them are free.</summary>
    public static uint FreePages => MemoryImports.FreePages();

    /// <summary>The size of a page, in bytes.</summary>
    public static uint PageSize => MemoryImports.PageSize();

    /// <summary>The garbage collections of the system so far.</summary>
    public static uint Collections => MemoryImports.Collections();
}
