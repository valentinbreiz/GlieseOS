// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;
using Wacs.Core.Runtime;
using Wacs.Core.Runtime.Types;
using Wacs.Core.Types;
using Wacs.Core.Types.Defs;

namespace PegasiOS.Wasm;

/// <summary>
/// A host function as WACS calls one: it takes its arguments off the interpreter's operand
/// stack and puts its result back. WACS can also bind a delegate, but it then calls it through
/// reflection and boxes every argument, on each call.
/// </summary>
internal sealed class WacsHostFunction : IFunctionInstance
{
    private readonly WasmImportedFunction _import;
    private readonly WacsInstance _instance;

    public FunctionType Type { get; }

    public string Id { get; }

    public bool IsAsync => false;

    public string Name => _import.Name;

    public bool IsExport { get; set; }

    /// <param name="module">The module name the function is imported under.</param>
    /// <param name="import">The host's function.</param>
    /// <param name="instance">The module the function is bound for: its memory is handed to the function on each call.</param>
    public WacsHostFunction(string module, WasmImportedFunction import, WacsInstance instance)
    {
        _import = import;
        _instance = instance;
        Id = $"{module}.{import.Name}";

        ValType[] parameters = new ValType[import.ParameterCount];
        for (int i = 0; i < parameters.Length; i++)
        {
            parameters[i] = ValType.I32;
        }

        Type = new FunctionType(new ResultType(parameters), import.ReturnsValue ? new ResultType(ValType.I32) : ResultType.Empty);
    }

    /// <summary>The name is the import's: WACS has nothing to rename.</summary>
    public void SetName(string name)
    {
    }

    public void Invoke(ExecContext context)
    {
        // The last argument is on top of the stack. The arguments are the call's own: a
        // function that calls the module back can be entered again before it returns.
        Span<int> arguments = stackalloc int[_import.ParameterCount];
        for (int i = arguments.Length - 1; i >= 0; i--)
        {
            arguments[i] = context.OpStack.PopI32();
        }

        ExecContext? outer = _instance.EnterHost(context);
        int result;
        try
        {
            result = _import.Function(_instance.HostMemory, arguments);
        }
        finally
        {
            _instance.LeaveHost(outer);
        }

        if (_import.ReturnsValue)
        {
            context.OpStack.PushI32(result);
        }
    }
}
