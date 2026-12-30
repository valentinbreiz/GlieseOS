// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;

namespace PegasiOS.Wasm;

/// <summary>
/// A module could not be loaded, or stopped while it ran: it is not valid, it imports something
/// the host does not give, or it trapped (a read outside its memory, a division by zero, an
/// unreachable instruction). The module's instance is not to be called again.
/// </summary>
internal sealed class WasmException : Exception
{
    public WasmException(string message) : base(message)
    {
    }

    public WasmException(string message, Exception inner) : base(message, inner)
    {
    }
}
