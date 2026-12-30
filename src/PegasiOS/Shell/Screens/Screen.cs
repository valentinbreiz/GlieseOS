// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;
using Aura.UI.Components;
using Aura.UI.Layout;
using Aura.UI.Touch;
using PegasiOS.Processes;

namespace PegasiOS.Shell.Screens;

/// <summary>
/// One screen of the shell: it fills the space between the status bar and the navigation bar,
/// and lays its components out one under the other with the kit's stack layout.
/// </summary>
internal abstract class Screen : Container
{
    /// <summary>Space between the edge of the screen and its content.</summary>
    protected const int Margin = 24;

    /// <summary>Space between two components of the screen.</summary>
    private const int Spacing = 24;

    /// <summary>How much larger than the font a screen's title is drawn.</summary>
    private const int TitleScale = 2;

    private readonly StackNode _stack = new()
    {
        Spacing = Spacing,
        Padding = new Thickness(Margin, Margin, Margin, Margin)
    };

    /// <summary>What the serial log calls the screen.</summary>
    public string Name { get; }

    /// <summary>
    /// The process the screen is the face of, for an app whose code is loaded. Null for a
    /// screen of the shell's own, and for an app that is not loaded.
    /// </summary>
    public RunningProcess? Process { get; protected set; }

    protected PhoneShell Shell { get; }

    /// <summary>The width a component has when it spans the screen between its margins.</summary>
    protected int ContentWidth => Width - (Margin * 2);

    protected Screen(PhoneShell shell, string name)
        : base(0, shell.ContentTop, shell.Width, shell.ContentHeight, "window.screen")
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
    /// Called when Back is pressed while the screen is the one shown.
    /// </summary>
    /// <returns>True when the screen did something of it: the shell then stays on the screen.</returns>
    public virtual bool TakesBack()
    {
        return false;
    }

    /// <summary>
    /// Called when Back left the screen from its main page, once the shell has hidden it and
    /// before it shows the screen it was opened from. Home, or a screen opened over this one,
    /// does not call it.
    /// </summary>
    public virtual void Left()
    {
    }

    /// <summary>Adds the screen's title, in large letters, at the top.</summary>
    /// <returns>The title, for a screen that changes what it says.</returns>
    protected ScaledLabel AddTitle(string title)
    {
        ScaledLabel label = new(title, TouchSkin.TextColor, TitleScale, 0, 0);
        Add(label, Alignment.Start);
        return label;
    }

    /// <summary>
    /// Adds a component under the ones already on the screen. Stretch gives it the content's width;
    /// the other alignments keep its own and place it left, centered or right.
    /// </summary>
    /// <param name="component">The component to add.</param>
    /// <param name="alignment">Where the component sits across the screen.</param>
    /// <param name="topMargin">Space above the component, on top of the screen's spacing.</param>
    protected void Add(Component component, Alignment alignment = Alignment.Stretch, int topMargin = 0)
    {
        AddChild(component);
        _stack.Children.Add(new ControlNode(component)
        {
            HorizontalAlignment = alignment,
            Margin = new Thickness(0, topMargin, 0, 0)
        });
    }

    /// <summary>
    /// Adds an element of a layout under the ones already on the screen. Its components are made
    /// children of the screen with AddChild.
    /// </summary>
    protected void AddNode(LayoutNode node)
    {
        _stack.Children.Add(node);
    }

    /// <summary>Takes every component off the screen and frees it, for a screen that builds itself again.</summary>
    protected void RemoveComponents()
    {
        for (int i = 0; i < Children.Count; i++)
        {
            Children[i].Dispose();
        }

        Children.Clear();
        _stack.Children.Clear();
        MarkDirty();
    }

    /// <summary>Places the components added so far. A screen calls it once it has added them all.</summary>
    /// <param name="below">The height the components leave free at the screen's bottom: a keyboard's.</param>
    protected void Arrange(int below = 0)
    {
        _stack.Measure();
        _stack.Arrange(0, 0, Width, Height - below);
        MarkDirty();
    }
}
