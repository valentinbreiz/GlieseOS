// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;

namespace PegasiOS.Sdk;

/// <summary>
/// What the system calls in an app: the two exports of the world in wit/pegasi.wit. NetWasm
/// writes the other half of this class from that file.
/// <para>
/// An exception the app's code does not catch stops the app: the system knows only that one
/// was thrown, so what it said goes to the log first.
/// </para>
/// </summary>
public static partial class ProgramExports
{
    /// <summary>Called once, when the app is loaded: the app's own Program.Start.</summary>
    public static partial void Start()
    {
        try
        {
            AppProgram.Start();
        }
        catch (Exception exception)
        {
            App.Log($"not caught: {exception.Message}");
            throw;
        }
    }

    /// <summary>Called for an event of the layout and for a timer, with the action the app gave for it.</summary>
    public static partial void Run(uint action)
    {
        try
        {
            App.Run(action);
        }
        catch (Exception exception)
        {
            App.Log($"not caught: {exception.Message}");
            throw;
        }
    }
}
