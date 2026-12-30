# Task Manager

The Task Manager shows what the phone runs, ends an app and shows one. The Store installs it, and it is behind the Tasks tile.

<p align="center">
  <img src="../../docs/images/task-manager.png" alt="The Task Manager running in GlieseOS" width="320"><br>
  <sub>The Task Manager, an app in WebAssembly, in the PinePhone virtual machine. The game waits while another app is shown.</sub>
</p>

It shows the CPU's load, the memory, the up time, the threads and the collections, then the processes with their share of the CPU and the memory each holds, once a second. Tap a process to select it: End task ends an app, which starts afresh the next time its tile is opened, and Switch to shows it. The shell is a process too, and runs as long as the phone: it cannot be ended.

The system gives times that only grow. A share of the CPU is how much a process's time grew since the sample before, over how much the clock did. [Processes](../../docs/app-architecture.md#processes) has how the kernel counts that time, and the memory: an app's is all it takes of the system, and the shell's is the rest of what is in use.

Its code is about 350 lines of C#, which make a module of 74 KB with the runtime it carries.

## What it reaches

An app reaches nothing of the system but the interfaces its manifest names. The Task Manager's names three:

| Interface | What the Task Manager does with it |
|---|---|
| `system` | reads the phone's up time |
| `memory` | reads the page allocator's pages, and how many times the collector ran |
| `processes` | reads the processes with the CPU time and the memory of each, and the count of threads, ends an app, shows one |

## Sources

| File | What it holds |
|---|---|
| `package.xml` | the manifest |
| `TaskManager.xml` | the screen: a card of figures, the list of processes and two buttons |
| `Program.cs` | what fills the screen once a second, and answers its buttons |
| `ProcessRow.cs` | a process as the list shows it |
| `ProcessSample.cs` | what a process had when the shares were last measured |
| `TextFormats.cs` | how the Task Manager writes a share, a size and a duration |

`make apps` builds the package under `packages/TaskManager/`, which the Store installs once it is published.

What the Task Manager stands on in the kernel:

| Path | What it holds |
|---|---|
| [`src/Processes/`](../../src/Processes) | the table of the phone's processes, and where the time of the kernel's loop went |
| [`src/Apps/Interfaces/ProcessesInterface.cs`](../../src/Apps/Interfaces/ProcessesInterface.cs) | the `processes` interface |
| [`src/Apps/Interfaces/MemoryInterface.cs`](../../src/Apps/Interfaces/MemoryInterface.cs) | the `memory` interface |
| [`src/Apps/Interfaces/SystemInterface.cs`](../../src/Apps/Interfaces/SystemInterface.cs) | the `system` interface |
