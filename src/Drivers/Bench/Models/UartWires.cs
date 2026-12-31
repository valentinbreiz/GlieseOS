namespace GlieseOS.Drivers.Bench.Models;

/// <summary>The pins of a model of a serial line, and the engine's place among their functions.</summary>
internal sealed record UartWires(uint ClearToSend, uint Ready, uint Send, uint Receive, uint Function);
