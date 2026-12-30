// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

namespace PegasiOS.Wasm;

/// <summary>One function of a <see cref="WasmImports"/>: its name, its shape and the host's code.</summary>
internal sealed class WasmImportedFunction
{
    /// <summary>The name the module imports the function under.</summary>
    public string Name { get; }

    /// <summary>How many 32-bit integers the function takes.</summary>
    public int ParameterCount { get; }

    /// <summary>Whether the function returns a 32-bit integer, or nothing.</summary>
    public bool ReturnsValue { get; }

    /// <summary>The host's code, called each time the module calls the function.</summary>
    public WasmHostFunction Function { get; }

    public WasmImportedFunction(string name, int parameterCount, bool returnsValue, WasmHostFunction function)
    {
        Name = name;
        ParameterCount = parameterCount;
        ReturnsValue = returnsValue;
        Function = function;
    }
}
