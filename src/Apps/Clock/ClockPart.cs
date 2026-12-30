using Aura.UI.Touch.Layout;

namespace GlieseOS.Apps.Clock;

/// <summary>A part of Clock: a row of its first page, and the pages under it.</summary>
internal abstract class ClockPart
{
    private readonly AppHost _app;

    /// <summary>What the part's row says.</summary>
    public abstract string Title { get; }

    protected ClockPart(AppHost app)
    {
        _app = app;
    }

    /// <summary>What the part is doing, for the second line of its row.</summary>
    public abstract string Summary();

    /// <summary>Shows the part's first page.</summary>
    public abstract void Open();

    /// <summary>Back was asked for on one of the part's pages.</summary>
    /// <returns>False on the first of them: Back then leaves the part.</returns>
    public virtual bool Back()
    {
        return false;
    }

    /// <summary>Fills the page shown again: the minute changed, or something rang over it.</summary>
    public virtual void Refresh()
    {
    }

    /// <summary>Called at each pass while the part is shown.</summary>
    public virtual void Pass()
    {
    }

    protected LayoutElement Element(string id)
    {
        return _app.Find(id);
    }

    protected void Show(string page)
    {
        Element(page).SetShown(true);
        _app.Log($"page {page}");
    }

    protected void Log(string text)
    {
        _app.Log(text);
    }

    /// <summary>Opens the dialog that only tells.</summary>
    protected void Notice(string text)
    {
        Element("notice").SetText(text);
        Element("notice").SetShown(true);
    }
}
