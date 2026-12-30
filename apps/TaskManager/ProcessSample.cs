// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

namespace TaskManager;

/// <summary>What a process had when the shares were last measured.</summary>
internal readonly struct ProcessSample
{
    public int Id { get; }

    public uint CpuTime { get; }

    public int Share { get; }

    public ProcessSample(int id, uint cpuTime, int share)
    {
        Id = id;
        CpuTime = cpuTime;
        Share = share;
    }
}
