// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;
using PegasiOS.Hardware;
using PegasiOS.Network;
using PegasiOS.Packages;
using PegasiOS.Processes;
using PegasiOS.Settings;
using PegasiOS.Storage;

namespace PegasiOS.Apps.Interfaces;

/// <summary>
/// What of the phone the system's interfaces work on: its processes, what the kernel found of
/// the machine, its settings, its network, its storage, its packages, and its screen for a
/// function the phone waits in.
/// The shell has one, and the interfaces of every app are made over it. An app never holds
/// it: an interface hands out what its own functions give, to an app whose manifest names it.
/// </summary>
internal sealed class PhoneServices
{
    /// <summary>The phone's processes.</summary>
    public ProcessTable Processes { get; }

    /// <summary>What the kernel found of the machine.</summary>
    public PhoneFacts Facts { get; }

    /// <summary>The phone's settings, and its time, which they put in its time zone.</summary>
    public PhoneSettings Settings { get; }

    /// <summary>The phone's network, for how it is set.</summary>
    public INetwork Network { get; }

    /// <summary>The phone's storage.</summary>
    public IFileStore Storage { get; }

    /// <summary>The phone's packages, and the repository more come from.</summary>
    public IPackageManager Packages { get; }

    /// <summary>
    /// Puts the screen on the panel as it is now. The kernel has one loop, which draws
    /// nothing while a function of the system runs: one that takes a while calls this to show
    /// how far it is.
    /// </summary>
    public Action ShowFrame { get; }

    public PhoneServices(ProcessTable processes, PhoneFacts facts, PhoneSettings settings, INetwork network, IFileStore storage, IPackageManager packages, Action showFrame)
    {
        Processes = processes;
        Facts = facts;
        Settings = settings;
        Network = network;
        Storage = storage;
        Packages = packages;
        ShowFrame = showFrame;
    }
}
