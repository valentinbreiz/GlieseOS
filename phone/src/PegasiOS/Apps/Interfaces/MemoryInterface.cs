// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using Cosmos.Kernel.System.Diagnostics;
using PegasiOS.Apps.Abi;
using PegasiOS.Wasm;

namespace PegasiOS.Apps.Interfaces;

/// <summary>The "memory" interface: the kernel's page allocator and its collector, in figures.</summary>
internal static class MemoryInterface
{
    public const string Name = "memory";

    public static WasmImports Create()
    {
        WasmImports imports = new(AppAbi.Interface(Name));

        // The page allocator: its pool, what is free of it, and the size of a page in bytes.
        imports.AddFunction("total-pages", 0, (memory, arguments) => Clamp(MemoryDiagnostics.TotalPages));
        imports.AddFunction("free-pages", 0, (memory, arguments) => Clamp(MemoryDiagnostics.FreePages));
        imports.AddFunction("page-size", 0, (memory, arguments) => Clamp(MemoryDiagnostics.PageSizeBytes));

        // collections(): the garbage collections so far.
        imports.AddFunction("collections", 0, (memory, arguments) => MemoryDiagnostics.TotalCollections);
        return imports;
    }

    private static int Clamp(ulong value)
    {
        return value > int.MaxValue ? int.MaxValue : (int)value;
    }
}
