// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;
using System.Collections.Generic;
using Wacs.Core.Runtime;
using Wacs.Core.Runtime.Exceptions;
using Wacs.Core.Runtime.Types;

namespace PegasiOS.Wasm;

/// <summary>A module loaded by <see cref="WacsEngine"/>.</summary>
internal sealed class WacsInstance : IWasmInstance
{
    private readonly WasmRuntime _runtime;
    private readonly string _name;
    private readonly WasmLoadOptions _options;
    private readonly InvokerOptions _invokerOptions;
    private readonly Dictionary<string, Delegates.GenericFuncs> _invokers = [];
    private MemoryInstance? _memory;

    /// <summary>The interpreter's state while a function of the host runs for the module, null otherwise.</summary>
    private ExecContext? _hostCall;

    /// <summary>True while the host calls the module back from one of its functions.</summary>
    private bool _callingBack;

    public Span<byte> Memory
    {
        get
        {
            if (_memory is null)
            {
                throw new InvalidOperationException("The module has no memory the host reaches.");
            }

            return _memory.Data;
        }
    }

    /// <summary>The module's memory as a function of the host is handed it: empty when the module has none.</summary>
    internal Span<byte> HostMemory => _memory is null ? [] : _memory.Data;

    /// <param name="runtime">The WACS runtime the module is instantiated in.</param>
    /// <param name="name">The name the module is registered under in that runtime.</param>
    /// <param name="options">How the module is run.</param>
    public WacsInstance(WasmRuntime runtime, string name, WasmLoadOptions options)
    {
        _runtime = runtime;
        _name = name;
        _options = options;
        _invokerOptions = new InvokerOptions
        {
            SynchronousExecution = true,
            GasLimit = options.CallBudget
        };
    }

    public bool Exports(string function)
    {
        return _runtime.TryGetExportedFunction((_name, function), out _);
    }

    public int Call(string function, params ReadOnlySpan<int> arguments)
    {
        try
        {
            if (!_invokers.TryGetValue(function, out Delegates.GenericFuncs? invoker))
            {
                FuncAddr address = _runtime.GetExportedFunction((_name, function));
                invoker = _runtime.CreateInvoker(address, _invokerOptions);
                _invokers[function] = invoker;
            }

            object[] boxed = arguments.Length == 0 ? [] : new object[arguments.Length];
            for (int i = 0; i < boxed.Length; i++)
            {
                boxed[i] = arguments[i];
            }

            Value[] results = _hostCall is null ? invoker(boxed) : CallBack(invoker, boxed, _hostCall);
            return results.Length == 0 ? 0 : (int)results[0];
        }
        catch (InsufficientGasException)
        {
            throw new WasmException($"{function}: the call ran past the {_options.CallBudget} instructions one may run.");
        }
        catch (UnhandledWasmException)
        {
            // WACS names the exception by the type of its own that holds it.
            throw new WasmException($"{function}: the module threw an exception it did not catch.");
        }
        catch (Exception ex)
        {
            // A host function that refused the call throws a WasmException whose message says
            // which and why; WACS reports a trap, a missing export and a fault of its own each
            // with a type of its own. The host stops the module the same way for all of them.
            throw new WasmException($"{function}: {ex.Message}", ex);
        }
    }

    /// <summary>The memory the host gave the module.</summary>
    internal void UseMemory(MemoryInstance memory)
    {
        _memory = memory;
    }

    /// <summary>Once the module is instantiated: finds the memory it defines itself, if the host named one.</summary>
    internal void UseOwnMemory()
    {
        if (_options.OwnMemory is null)
        {
            return;
        }

        if (!_runtime.TryGetExportedMemory((_name, _options.OwnMemory), out MemoryInstance memory))
        {
            throw new WasmException($"The module exports no memory named '{_options.OwnMemory}'.");
        }

        _memory = memory;
    }

    /// <summary>A function of the host starts running for the module.</summary>
    /// <returns>What to hand <see cref="LeaveHost"/> when it returns.</returns>
    internal ExecContext? EnterHost(ExecContext context)
    {
        ExecContext? outer = _hostCall;
        _hostCall = context;
        return outer;
    }

    internal void LeaveHost(ExecContext? outer)
    {
        _hostCall = outer;
    }

    /// <summary>Calls the module from inside a function of the host, which the module is waiting for.</summary>
    private Value[] CallBack(Delegates.GenericFuncs invoker, object[] arguments, ExecContext context)
    {
        if (!_options.CallsBack)
        {
            throw new WasmException("a function of the host called the module back, which the module was not loaded for.");
        }

        if (_callingBack)
        {
            // Each call back is a call of the kernel's own stack: a module that answers one by
            // asking for another would take all of it.
            throw new WasmException("the module asked for a call back from inside one.");
        }

        // WACS's invoker takes a call for one made inside another when the operand stack holds
        // a value, and then puts the interpreter back where it was. A value of the host's own
        // makes it so whatever the module left there. It goes with what the call leaves.
        int height = context.OpStack.Count;
        long steps = context.steps;
        context.OpStack.PushI32(0);
        _callingBack = true;
        try
        {
            return invoker(arguments);
        }
        finally
        {
            _callingBack = false;
            while (context.OpStack.Count > height)
            {
                context.OpStack.PopAny();
            }

            // The invoker counts instructions from 0: what the call back ran is added to what
            // the call it was made in had run, so that one budget holds for both.
            context.steps += steps;
        }
    }
}
