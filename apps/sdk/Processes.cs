// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

namespace PegasiOS.Sdk;

/// <summary>
/// The phone's processes, and the two things a task manager does to one: the "processes"
/// interface. An app has it when its package.xml asks, with
/// &lt;Uses interface="processes" /&gt;; without it, the app is not loaded.
/// </summary>
public static class Processes
{
    /// <summary>
    /// The time the times of the processes are compared with, in milliseconds: a share of the
    /// CPU is how much a process's time grew between two reads, over how much this clock did.
    /// </summary>
    public static uint Clock => ProcessesImports.Clock();

    /// <summary>How many threads the system has.</summary>
    public static int ThreadCount => (int)ProcessesImports.ThreadCount();

    /// <summary>The processes: the shell first, then the apps in the order they started.</summary>
    public static Process[] All()
    {
        return ProcessesImports.All();
    }

    /// <summary>Ends an app. One that ends itself goes once the action that asked returns.</summary>
    public static RequestResult End(int id)
    {
        return ProcessesImports.End(id);
    }

    /// <summary>Puts an app on the screen.</summary>
    public static RequestResult SwitchTo(int id)
    {
        return ProcessesImports.SwitchTo(id);
    }
}
