using System.Runtime.InteropServices;
using Cosmos.Kernel.System;
using GlieseOS.Drivers.Machine;
using GlieseOS.Drivers.Power;

namespace GlieseOS.Hardware;

/// <summary>
/// Restarts the machine and turns it off, which on ARM64 its firmware does when it is asked
/// (PSCI). What differs is the instruction that asks. Cosmos 3.0.109 has the one of a virtual
/// machine, a call to a hypervisor. The watch's firmware takes a call to the secure monitor: its
/// device tree, its ACPI table and its UEFI firmware's own restart all say so.
/// </summary>
internal static partial class MachinePower
{
    /// <summary>The functions of PSCI that turn the machine off and restart it.</summary>
    private const uint SystemOff = 0x84000008;
    private const uint SystemReset = 0x84000009;

    /// <summary>Whether the machine can restart into fastboot, where its bootloader waits for a computer that flashes it.</summary>
    public static bool HasFastboot => Pm5100RestartReason.Current is not null;

    /// <summary>Restarts the machine: its bootloader starts what it is set to.</summary>
    /// <returns>Only when the firmware refused: its answer, below 0.</returns>
    public static int Restart()
    {
        if (!MachineDevices.IsPixelWatch3)
        {
            Power.Reboot();
        }

        return CallSecureMonitor(SystemReset);
    }

    /// <summary>Restarts the machine into fastboot, on one that has it (<see cref="HasFastboot"/>).</summary>
    /// <returns>Only when it did not: why. The next restart is then a plain one.</returns>
    public static string RestartToFastboot()
    {
        if (Pm5100RestartReason.Current is not Pm5100RestartReason reason)
        {
            return "no fastboot";
        }

        if (reason.AskForFastboot() is string failure)
        {
            return failure;
        }

        int answer = Restart();
        reason.TakeBack();
        return $"refused, {answer}";
    }

    /// <summary>Turns the machine off.</summary>
    /// <returns>Only when the firmware refused: its answer, below 0.</returns>
    public static int ShutDown()
    {
        if (!MachineDevices.IsPixelWatch3)
        {
            Power.Shutdown();
        }

        return CallSecureMonitor(SystemOff);
    }

    [LibraryImport("*", EntryPoint = "gliese_secure_monitor_call")]
    private static partial int CallSecureMonitor(uint function);
}
