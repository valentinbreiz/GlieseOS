using System;
using System.Collections.Generic;
using System.Drawing;
using GlieseOS.Apps;
using GlieseOS.Layout;

namespace GlieseOS.Ui.Blocks;

/// <summary>
/// A CommandBar. A phone keeps it at the bottom of the screen; the watch has no room for a
/// bar that stays, so its commands are round buttons at the end of the column, each with its
/// word under it.
/// </summary>
internal sealed class CommandsBlock : Block
{
    /// <summary>The diameter of a command's button, and the least it has where the panel is narrow.</summary>
    private const int MaxDiameter = 68;
    private const int MinDiameter = 44;

    /// <summary>The most room a command takes across, and the space kept between two buttons.</summary>
    private const int MaxSlot = 118;
    private const int SlotPadding = 6;

    private const int LabelGap = 4;

    /// <summary>How opaque the picture of a command that cannot be used now is drawn.</summary>
    private const byte OffOpacity = 80;

    private readonly List<CommandElement> _commands = [];

    public override int GapAbove => 20;

    public CommandsBlock(AppHost host) : base(host, "CommandBar")
    {
    }

    public void Add(CommandElement command)
    {
        _commands.Add(command);
    }

    public override void Measure(int width)
    {
        Height = _commands.Count == 0 ? 0 : MaxDiameter + LabelGap + WatchText.Small.LineHeight;
    }

    public override void Draw(Painter painter, int top)
    {
        Place(painter, top, out int left, out int slot, out int diameter);
        for (int i = 0; i < _commands.Count; i++)
        {
            CommandElement command = _commands[i];
            int middle = left + (i * slot) + (slot / 2);
            int discTop = top + ((MaxDiameter - diameter) / 2);
            Color fill = PressedItem == i ? WatchColors.SurfacePressed : WatchColors.Surface;
            Paint.FillDisc(painter.Canvas, middle - (diameter / 2), discTop, diameter, fill);

            if (command.Glyph is not null)
            {
                int glyphWidth = WatchSkin.WidthOf(command.Glyph);
                int glyphHeight = WatchSkin.HeightOf(command.Glyph);
                WatchSkin.Draw(painter.Canvas, command.Glyph, middle - (glyphWidth / 2), discTop + ((diameter - glyphHeight) / 2), command.Enabled ? byte.MaxValue : OffOpacity);
            }

            int room = slot - 4;
            int width = command.Label.WidthFor(room);
            Color color = command.Enabled ? WatchColors.DimText : WatchColors.OffText;
            WatchText.Draw(painter.Canvas, command.Label.For(room), WatchText.Small, color, middle - (width / 2), top + MaxDiameter + LabelGap);
        }
    }

    public override int ItemAt(Painter painter, int top, int x, int y)
    {
        if (_commands.Count == 0 || y < top || y >= top + Height)
        {
            return NoItem;
        }

        Place(painter, top, out int left, out int slot, out _);
        if (x < left)
        {
            return NoItem;
        }

        int index = (x - left) / slot;
        return index < _commands.Count && _commands[index].Enabled ? index : NoItem;
    }

    public override void Tap(int item)
    {
        if (item >= 0 && item < _commands.Count)
        {
            Host.Raise(_commands[item].OnClick);
        }
    }

    /// <summary>Where the commands are on the panel: they share the width the panel leaves their row.</summary>
    private void Place(Painter painter, int top, out int left, out int slot, out int diameter)
    {
        int count = Math.Max(1, _commands.Count);
        slot = Math.Min(painter.WidthAt(top, Height) / count, MaxSlot);
        diameter = Math.Clamp(slot - (SlotPadding * 2), MinDiameter, MaxDiameter);
        left = painter.CenterX - (slot * count / 2);
    }
}
