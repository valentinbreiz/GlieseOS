using System.Collections.Generic;

namespace GlieseOS.Drivers.Bench.Models;

/// <summary>
/// What the models of a bench saw a driver do that the watch would not forgive: a register of
/// a block whose clock is off, a pin of the secure world, a register no model knows. A run
/// that leaves a line here failed, whatever its transfers returned.
/// </summary>
internal sealed class BenchLedger
{
    public List<string> Violations { get; } = [];

    public void Violation(string text)
    {
        Violations.Add(text);
    }
}
