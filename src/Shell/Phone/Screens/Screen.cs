// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;
using Aura.UI.Screens;
using Aura.UI.Touch;
using GlieseOS.Processes;

namespace GlieseOS.Shell.Phone.Screens;

/// <summary>
/// One screen of the shell: the kit's view of a phone's screen, in the space between the status
/// bar and the navigation bar.
/// </summary>
internal abstract class Screen : PhoneView
{
    /// <summary>What the serial log calls the screen.</summary>
    public string Name { get; }

    /// <summary>
    /// The process the screen is the face of, for an app whose code is loaded. Null for a
    /// screen of the shell's own, and for an app that is not loaded.
    /// </summary>
    public RunningProcess? Process { get; protected set; }

    /// <summary>Whether the screen has work left from its last pass, and wants the next one at once.</summary>
    public virtual bool IsLate => false;

    protected PhoneShell Shell { get; }

    protected Screen(PhoneShell shell, string name)
        : base(0, shell.ContentTop, shell.Width, shell.ContentHeight, Theme.GetFrame("window.screen"))
    {
        Shell = shell;
        Name = name;
    }

    /// <summary>Called once per frame while the screen is the one shown.</summary>
    public virtual void Tick(DateTime now)
    {
    }

    /// <summary>Called when the screen becomes the one shown, before its first pass.</summary>
    public virtual void Shown()
    {
    }

    /// <summary>
    /// Called when Back left the screen from its main page, once the shell has hidden it and
    /// before it shows the screen it was opened from. Home, or a screen opened over this one,
    /// does not call it.
    /// </summary>
    public virtual void Left()
    {
    }
}
