using System.Drawing;

namespace GlieseOS.Ui.Blocks;

/// <summary>
/// The keys that type an address, a time, a date or a length of time: the ten digits, what
/// separates two numbers (two zeros for a length of time, which needs no separator), and one
/// that takes the last character away. Three rows of four, so that they are
/// on the round panel together with the field above them and the dialog's buttons under them.
/// </summary>
internal static class Keypad
{
    /// <summary>The height of the keys together.</summary>
    public const int Height = (Rows * KeyHeight) + ((Rows - 1) * Gap);

    /// <summary>What the key that takes a character away stands for.</summary>
    public const char Erase = '<';

    private const int Rows = 3;
    private const int Columns = 4;
    private const int KeyWidth = 74;
    private const int KeyHeight = 54;
    private const int Gap = 6;
    private const int Radius = 20;
    private const string EraseText = "del";

    /// <summary>The key of what separates two numbers, which depends on what is typed.</summary>
    private const char Separator = '.';

    /// <summary>The keys, a row after the other.</summary>
    private const string Keys = "123<456.7890";

    /// <summary>The character of a key.</summary>
    /// <param name="separator">What separates two numbers of what is typed.</param>
    public static char CharacterOf(int key, char separator)
    {
        return Keys[key] == Separator ? separator : Keys[key];
    }

    /// <summary>Draws the keys, their top at that height of the panel, the one under the finger lit.</summary>
    public static void Draw(Painter painter, int top, int pressed, char separator)
    {
        for (int key = 0; key < Keys.Length; key++)
        {
            int x = LeftOf(painter, key % Columns);
            int y = top + (key / Columns * (KeyHeight + Gap));
            Paint.FillRounded(painter.Canvas, x, y, KeyWidth, KeyHeight, Radius, key == pressed ? WatchColors.SurfacePressed : WatchColors.Surface);

            char character = CharacterOf(key, separator);
            bool erases = character == Erase;
            string text = erases ? EraseText : character == KeyedText.TwoZeros ? "00" : character.ToString();
            TextStyle style = erases ? WatchText.Small : WatchText.Body;
            Color color = erases ? WatchColors.DimText : WatchColors.Text;
            WatchText.Draw(painter.Canvas, text, style, color, x + ((KeyWidth - WatchText.Measure(text, style)) / 2), y + ((KeyHeight - style.LineHeight) / 2));
        }
    }

    /// <summary>The key at that place of the panel, <see cref="Block.NoItem"/> between two.</summary>
    public static int KeyAt(Painter painter, int top, int x, int y)
    {
        for (int key = 0; key < Keys.Length; key++)
        {
            int left = LeftOf(painter, key % Columns);
            int keyTop = top + (key / Columns * (KeyHeight + Gap));
            if (x >= left && x < left + KeyWidth && y >= keyTop && y < keyTop + KeyHeight)
            {
                return key;
            }
        }

        return Block.NoItem;
    }

    private static int LeftOf(Painter painter, int column)
    {
        const int Width = (Columns * KeyWidth) + ((Columns - 1) * Gap);
        return painter.CenterX - (Width / 2) + (column * (KeyWidth + Gap));
    }
}
