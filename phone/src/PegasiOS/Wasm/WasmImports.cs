// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System.Collections.Generic;

namespace PegasiOS.Wasm;

/// <summary>
/// What a host gives the modules it runs, under one import module name: functions over 32-bit
/// integers, and at most one memory. A module is loaded with one of these for each module name
/// it imports from, and can call nothing else: what is not there does not exist for it.
/// </summary>
internal sealed class WasmImports
{
    private readonly List<WasmImportedFunction> _functions = [];

    /// <summary>The module name the imports are declared under ("env", "processes").</summary>
    public string Module { get; }

    /// <summary>The name of the memory the host gives, null when the module brings its own.</summary>
    public string? MemoryName { get; private set; }

    /// <summary>The size of that memory in pages of 64 KiB. It never grows.</summary>
    public int MemoryPages { get; private set; }

    /// <summary>What fills that memory before the module is loaded into it, null to leave it zeroed.</summary>
    public WasmMemoryPreparer? PrepareMemory { get; private set; }

    /// <summary>The functions the host gives, in the order they were added.</summary>
    public IReadOnlyList<WasmImportedFunction> Functions => _functions;

    public WasmImports(string module)
    {
        Module = module;
    }

    /// <summary>Gives the module a memory of a fixed size.</summary>
    /// <param name="name">The name the module imports the memory under.</param>
    /// <param name="pages">Its size in pages of 64 KiB.</param>
    /// <param name="prepare">What fills it before the module is loaded into it, null to leave it zeroed.</param>
    public void SetMemory(string name, int pages, WasmMemoryPreparer? prepare = null)
    {
        MemoryName = name;
        MemoryPages = pages;
        PrepareMemory = prepare;
    }

    /// <summary>Gives the module a function that returns nothing.</summary>
    public void AddAction(string name, int parameterCount, WasmHostFunction function)
    {
        _functions.Add(new WasmImportedFunction(name, parameterCount, false, function));
    }

    /// <summary>Gives the module a function that returns a 32-bit integer.</summary>
    public void AddFunction(string name, int parameterCount, WasmHostFunction function)
    {
        _functions.Add(new WasmImportedFunction(name, parameterCount, true, function));
    }
}
