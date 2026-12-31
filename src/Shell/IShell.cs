// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using GlieseOS.Processes;

namespace GlieseOS.Shell;

/// <summary>
/// The interface of a device, as the kernel's loop runs it: a watch's (<see cref="Watch.WatchShell"/>)
/// or a phone's (<see cref="Phone.PhoneShell"/>). What is under it is the same for the two.
/// </summary>
internal interface IShell
{
    /// <summary>How long the loop waits after a pass that had nothing to draw, in milliseconds. 0 for not at all.</summary>
    uint IdleWait { get; }

    /// <summary>
    /// How long after a collection the loop asks for the next one, in milliseconds. It asks sooner
    /// when the memory in use has grown a lot since.
    /// </summary>
    long CollectPeriod { get; }

    /// <summary>Whether the garbage can be collected now: a collection holds the loop.</summary>
    bool CanCollect { get; }

    /// <summary>What the device runs, which the loop tells where its time and its memory went.</summary>
    ProcessTable Processes { get; }

    /// <summary>Reads the finger and the time, and moves what is shown.</summary>
    /// <returns>True when a frame has to be drawn.</returns>
    bool Update();

    /// <summary>Composes a frame and puts it on the panel.</summary>
    void Draw();

    /// <summary>Ends a pass of the loop: what no app was charged of it is the shell's own time.</summary>
    /// <param name="busyTicks">How long the pass took in Stopwatch ticks, without the time the loop waited.</param>
    void EndPass(long busyTicks);
}
