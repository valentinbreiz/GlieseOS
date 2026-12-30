// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using PegasiOS.Sdk;

namespace TaskManager;

/// <summary>A process as the list shows it.</summary>
internal sealed class ProcessRow
{
    public Process Process { get; }

    /// <summary>Its share of the CPU, in thousandths; -1 until it was sampled twice.</summary>
    public int Share { get; }

    public ProcessRow(Process process, int share)
    {
        Process = process;
        Share = share;
    }
}
