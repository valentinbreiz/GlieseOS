using System.IO;
using Aura.UI.Parser;
using Aura.UI.Skin;
using GlieseOS.Apps;
using GlieseOS.Ui;
using GlieseOS.Ui.Blocks;

namespace GlieseOS.Layout;

/// <summary>
/// Builds a watch's screen from a layout file of PegasiOS, as that file is: the same elements
/// and the same attributes, which PegasiOS's own loader documents
/// (src/PegasiOS/Shell/Layout/LayoutLoader.cs). A phone places them in a screen that is higher
/// than wide, with a bar at its top and one at its bottom; the watch places them in a column
/// that scrolls as a whole on a round panel:
/// <list type="bullet">
/// <item>Screen: its title goes on top of the column, under the time. Its onBack is raised
/// when the screen is pulled aside from its left edge.</item>
/// <item>Page: the same, with its own title.</item>
/// <item>Label: in the middle of the column, smaller when it is dim. size="large", which a phone
/// does not have, is a time that is looked at.</item>
/// <item>Card and Row: each row a shape of its own, its label over its value.</item>
/// <item>Switch: beside its row's label.</item>
/// <item>Swatches: discs, five a row.</item>
/// <item>ListBox: its rows are rows of the column. rows and fill say how high a phone makes
/// it, which the watch has no use for.</item>
/// <item>Button: in the middle of the column. quiet="true", which a phone does not have, is one
/// that is not in the accent.</item>
/// <item>Stack: what it holds, one under the other. A horizontal one that holds Buttons alone
/// has them side by side, when their words leave room for it.</item>
/// <item>TextArea: its text, which can be read and not changed.</item>
/// <item>CommandBar and Command: round buttons at the place the bar has in the file.</item>
/// <item>Dialog and its TextField: the whole panel, until one of its buttons is tapped.</item>
/// </list>
/// Wasm4 and GamePad, the elements of the phone's games, are not drawn: a file that has one
/// is refused, with the element's name.
/// </summary>
internal static class WatchLayout
{
    private const string DefaultCancelText = "Cancel";

    private static readonly string[] s_glyphNames = ["new-folder", "select", "select-all", "sort", "delete", "rename", "cancel", "set-up", "refresh", "save", "add"];

    /// <summary>Builds the elements of a layout file into an app.</summary>
    /// <param name="file">The file's name, for a message.</param>
    /// <param name="xml">The file's text.</param>
    /// <exception cref="InvalidDataException">The file is wrong, or has an element the watch does not draw.</exception>
    public static void Build(string file, string xml, AppHost host)
    {
        NanoXMLNode? root = new NanoXMLDocument(xml).RootNode;
        if (root is null || root.Name != "Screen")
        {
            throw Error(file, "the root element must be <Screen>.");
        }

        host.SetScreen(Attribute(root, "title") ?? string.Empty, Attribute(root, "onBack"), Attribute(root, "onOpen"));
        foreach (NanoXMLNode child in root.SubNodes)
        {
            switch (child.Name)
            {
                case "Page":
                    BuildPage(file, child, host);
                    break;
                case "Dialog":
                    BuildDialog(file, child, host);
                    break;
                default:
                    BuildBlock(file, child, null, host);
                    break;
            }
        }
    }

    private static void BuildPage(string file, NanoXMLNode element, AppHost host)
    {
        PageElement page = new(host, Attribute(element, "title"));
        host.AddPage(page);
        Register(element, page, host);

        foreach (NanoXMLNode child in element.SubNodes)
        {
            if (child.Name is "Page" or "Dialog")
            {
                throw Error(file, $"<{child.Name}> cannot be in a <Page>.");
            }

            BuildBlock(file, child, page, host);
        }
    }

    private static void BuildBlock(string file, NanoXMLNode element, PageElement? page, AppHost host)
    {
        Block block;
        switch (element.Name)
        {
            case "Label":
                block = new LabelBlock(host, Attribute(element, "text") ?? string.Empty, Attribute(element, "color") == "dim", Attribute(element, "size") == "large", Flag(element, "wrap"));
                break;
            case "Card":
                block = BuildCard(file, element, host);
                break;
            case "ListBox":
                block = new ListBlock(host, Attribute(element, "onChange"), Attribute(element, "onTap"), Attribute(element, "onHold"), Attribute(element, "onMark"), Attribute(element, "onEnd"));
                break;
            case "Swatches":
                block = new SwatchesBlock(host, Attribute(element, "onChange"));
                break;
            case "CommandBar":
                block = BuildCommands(file, element, host);
                break;
            case "Button":
                block = BuildButton(element, host);
                break;
            case "TextArea":
                block = new TextAreaBlock(host);
                break;
            case "Stack" when IsButtonRow(element):
                block = BuildButtonRow(element, host);
                break;
            case "Stack":
                foreach (NanoXMLNode child in element.SubNodes)
                {
                    BuildBlock(file, child, page, host);
                }

                return;
            default:
                throw Error(file, $"<{element.Name}> is not an element the watch draws yet.");
        }

        block.Page = page;
        block.Hidden = Flag(element, "hidden");
        host.Add(block);
        Register(element, block, host);
    }

    private static ButtonBlock BuildButton(NanoXMLNode element, AppHost host)
    {
        return new ButtonBlock(host, Attribute(element, "text") ?? string.Empty, Attribute(element, "onClick"), Flag(element, "quiet"));
    }

    private static bool IsButtonRow(NanoXMLNode element)
    {
        if (Attribute(element, "orientation") != "horizontal")
        {
            return false;
        }

        foreach (NanoXMLNode child in element.SubNodes)
        {
            if (child.Name != "Button")
            {
                return false;
            }
        }

        return true;
    }

    private static ButtonRowBlock BuildButtonRow(NanoXMLNode element, AppHost host)
    {
        ButtonRowBlock row = new(host);
        foreach (NanoXMLNode child in element.SubNodes)
        {
            ButtonBlock button = BuildButton(child, host);
            button.Hidden = Flag(child, "hidden");
            row.Add(button);
            Register(child, button, host);
        }

        return row;
    }

    private static CardBlock BuildCard(string file, NanoXMLNode element, AppHost host)
    {
        CardBlock card = new(host);
        foreach (NanoXMLNode child in element.SubNodes)
        {
            if (child.Name != "Row")
            {
                throw Error(file, $"<{child.Name}> cannot be in a <Card>: a Card holds Rows.");
            }

            string label = Attribute(child, "label") ?? throw Error(file, "<Row> has no label.");

            // A Row can hold a Switch, in the place of its text: the id and the event are the switch's.
            SwitchElement? control = null;
            foreach (NanoXMLNode accessory in child.SubNodes)
            {
                if (accessory.Name != "Switch")
                {
                    throw Error(file, $"<{accessory.Name}> cannot be in a <Row>: a Row can hold one Switch.");
                }

                control = new SwitchElement(host, Flag(accessory, "checked"), Attribute(accessory, "onChange"));
                Register(accessory, control, host);
            }

            CardRow row = new(host, label, Attribute(child, "text") ?? string.Empty, control, Attribute(child, "onClick"));
            card.Add(row);
            Register(child, row, host);
        }

        return card;
    }

    private static CommandsBlock BuildCommands(string file, NanoXMLNode element, AppHost host)
    {
        CommandsBlock bar = new(host);
        foreach (NanoXMLNode child in element.SubNodes)
        {
            if (child.Name != "Command")
            {
                throw Error(file, $"<{child.Name}> cannot be in a <CommandBar>: a CommandBar holds Commands.");
            }

            CommandElement command = new(host, Glyph(Attribute(child, "icon")), Attribute(child, "text") ?? string.Empty, Attribute(child, "onClick"));
            bar.Add(command);
            Register(child, command, host);
        }

        return bar;
    }

    private static void BuildDialog(string file, NanoXMLNode element, AppHost host)
    {
        NanoXMLNode? field = null;
        foreach (NanoXMLNode child in element.SubNodes)
        {
            if (child.Name != "TextField" || field is not null)
            {
                throw Error(file, $"<{child.Name}> cannot be in a <Dialog>: a Dialog can hold one TextField.");
            }

            field = child;
        }

        DialogElement dialog = new(
            host,
            Attribute(element, "title") ?? string.Empty,
            Attribute(element, "text") ?? string.Empty,
            Attribute(element, "accept"),
            Attribute(element, "cancel") ?? DefaultCancelText,
            Attribute(element, "onAccept"),
            field is not null);
        Register(element, dialog, host);

        if (field is not null && dialog.Field is not null)
        {
            Register(field, dialog.Field, host);
        }
    }

    /// <summary>The picture of a command, null when the layout names none or the skin has none of that name.</summary>
    private static Frame? Glyph(string? name)
    {
        for (int i = 0; i < s_glyphNames.Length; i++)
        {
            if (s_glyphNames[i] == name)
            {
                return WatchSkin.GetFrame($"button.command.{name}");
            }
        }

        return null;
    }

    /// <summary>Gives the app's code the element, when the layout gives it an id.</summary>
    private static void Register(NanoXMLNode element, WatchElement built, AppHost host)
    {
        string? id = Attribute(element, "id");
        if (id is not null)
        {
            host.Register(id, built);
        }
    }

    /// <summary>The value of an attribute, null when the element does not have it.</summary>
    private static string? Attribute(NanoXMLNode element, string name)
    {
        return element.GetAttribute(name)?.Value;
    }

    /// <summary>An attribute that is "true" or "false": false when the element does not have it.</summary>
    private static bool Flag(NanoXMLNode element, string name)
    {
        return Attribute(element, name) == "true";
    }

    private static InvalidDataException Error(string file, string message)
    {
        return new InvalidDataException($"{file}: {message}");
    }
}
