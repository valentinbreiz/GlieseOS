using GlieseOS.Drivers;

namespace GlieseOS.Tests;

/// <summary>Time on the bench: nothing waits, and what was asked for is added up.</summary>
internal sealed class FakeDelay : IDelay
{
    /// <summary>The microseconds waited so far.</summary>
    public ulong Total { get; private set; }

    public void Wait(uint microseconds)
    {
        Total += microseconds;
    }

    public uint Pause(uint microseconds)
    {
        Total += microseconds;
        return microseconds;
    }
}
