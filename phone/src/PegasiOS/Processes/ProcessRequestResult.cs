// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

namespace PegasiOS.Processes;

/// <summary>What became of a request to end a process, or to show it.</summary>
internal enum ProcessRequestResult
{
    /// <summary>The request was carried out, or will be once the process that made it returns.</summary>
    Done = 0,

    /// <summary>No process has that id: it ended since the list was read.</summary>
    NotFound = 1,

    /// <summary>The process is part of the system: it has no screen and runs as long as the kernel.</summary>
    PartOfSystem = 2
}
