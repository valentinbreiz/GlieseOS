using GlieseOS.Apps;
using GlieseOS.Layout;

namespace GlieseOS.Ui.Blocks;

/// <summary>
/// A part of a watch screen's column: a title, a text, the rows of a card or of a list, a grid
/// of colors, a row of commands. A screen is its blocks one under the other, and the whole
/// column scrolls. A block is also the element the app's code reaches, when the layout gives
/// it an id.
/// </summary>
internal abstract class Block : WatchElement
{
    /// <summary>What <see cref="ItemAt"/> answers where nothing takes a tap.</summary>
    public const int NoItem = -1;

    /// <summary>The page the block is of, null for one the screen shows whatever its page.</summary>
    public PageElement? Page { get; set; }

    /// <summary>Hidden until the app's code shows it.</summary>
    public bool Hidden { get; set; }

    /// <summary>Where the block's top is in the column, which the column sets when it places its blocks.</summary>
    public int Top { get; set; }

    /// <summary>The block's height, once measured. A block of no height takes no place.</summary>
    public int Height { get; protected set; }

    /// <summary>The space the column leaves above the block.</summary>
    public virtual int GapAbove => 14;

    /// <summary>The item of the block that is under the finger, <see cref="NoItem"/> for none.</summary>
    public int PressedItem { get; set; } = NoItem;

    protected Block(AppHost host, string kind) : base(host, kind)
    {
    }

    /// <summary>Works out the block's height, for a column whose widest row is that wide.</summary>
    public abstract void Measure(int width);

    /// <summary>Draws the block, its top at that height of the panel.</summary>
    public abstract void Draw(Painter painter, int top);

    /// <summary>The item of the block that takes a tap at that place of the panel, when the block's top is at that height.</summary>
    public virtual int ItemAt(Painter painter, int top, int x, int y)
    {
        return NoItem;
    }

    /// <summary>The finger lifted on that item.</summary>
    public virtual void Tap(int item)
    {
    }

    /// <summary>Whether that item answers a finger that stays on it. Where it does not, a long press is a tap.</summary>
    public virtual bool CanHold(int item)
    {
        return false;
    }

    /// <summary>The finger stayed on that item.</summary>
    public virtual void Hold(int item)
    {
    }

    public override void Show()
    {
        Hidden = false;
        Host.Touch();
    }

    public override void Hide()
    {
        Hidden = true;
        Host.Touch();
    }
}
