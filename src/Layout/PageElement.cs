using GlieseOS.Apps;

namespace GlieseOS.Layout;

/// <summary>
/// A Page: elements of the screen that are shown together. A screen shows one of its pages at
/// a time, the first of the file at the start, and the app's code shows another.
/// </summary>
internal sealed class PageElement : WatchElement
{
    /// <summary>What the top of the screen says while the page is shown, null for the screen's own title.</summary>
    public string? Title { get; }

    /// <summary>How far the page is scrolled.</summary>
    public int Scroll { get; set; }

    public PageElement(AppHost host, string? title) : base(host, "Page")
    {
        Title = title;
    }

    public override void Show()
    {
        Host.ShowPage(this);
    }
}
