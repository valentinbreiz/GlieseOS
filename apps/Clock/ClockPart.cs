// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using GlieseOS.Sdk;

namespace ClockApp;

/// <summary>A part of Clock: a row of its first page, and the pages under it.</summary>
internal abstract class ClockPart
{
    /// <summary>The rows of a card that fit a phone's page, which does not scroll, with a button under them.</summary>
    private const int MostRowsOnPhone = 12;

    /// <summary>How many rows a card of the part can have.</summary>
    protected static int MostRows => Phone.Form == DeviceForm.Phone ? MostRowsOnPhone : int.MaxValue;

    /// <summary>What the part's row says.</summary>
    public abstract string Title { get; }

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

    /// <summary>Fills the page shown again when what it says changed. Called four times a second.</summary>
    public virtual void Pass()
    {
    }

    /// <summary>Called twenty times a second.</summary>
    public virtual void Tick()
    {
    }

    protected static void Show(string page)
    {
        App.Find(page).Show();
        App.Log($"page {page}");
    }

    /// <summary>Opens the dialog that only tells.</summary>
    protected static void Notice(string text)
    {
        Element notice = App.Find("notice");
        notice.SetText(text);
        notice.Show();
    }
}
