// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;
using System.Buffers.Binary;
using System.Text;
using Aura.UI.Touch;
using GlieseOS.Wasm;

namespace GlieseOS.Apps.Abi;

/// <summary>
/// Reads what an app passes the kernel when it is more than a number: a text, a list of texts,
/// the rows of a list. A module knows numbers only: a text is an address in the module's
/// memory and a length in bytes, in UTF-8, and a list is the address of that many elements.
/// The kernel checks every one against the memory before it reads a byte, and reads no more
/// than a screen or a line of the log has a use for: what it reads it copies into its own
/// memory. <see cref="AppWriter"/> is the other way.
/// </summary>
internal static class AppReader
{
    /// <summary>The longest text the kernel reads from an app, in bytes.</summary>
    public const int MaxLength = 4096;

    /// <summary>The most texts a list an app passes may have.</summary>
    public const int MaxItems = 1024;

    /// <summary>The most rows a card an app fills may have.</summary>
    public const int MaxCardRows = 64;

    /// <summary>The size of a text in a list: its address, then its length.</summary>
    private const int ItemSize = 2 * sizeof(int);

    /// <summary>Reads a text the module passes.</summary>
    /// <param name="function">The function the module called, for the message.</param>
    /// <exception cref="WasmException">The text is not inside the module's memory, or is too long.</exception>
    public static string Read(ReadOnlySpan<byte> memory, int address, int length, string function)
    {
        return Read(memory, address, length, function, MaxLength);
    }

    /// <summary>Reads a text the module passes, for a function that takes a longer one than most.</summary>
    /// <param name="function">The function the module called, for the message.</param>
    /// <param name="maxLength">The longest text the function takes, in bytes.</param>
    /// <exception cref="WasmException">The text is not inside the module's memory, or is too long.</exception>
    public static string Read(ReadOnlySpan<byte> memory, int address, int length, string function, int maxLength)
    {
        Check(memory, address, length, function);
        if (length > maxLength)
        {
            throw new WasmException($"{function}: a text of {length} bytes, and the system reads {maxLength} at most.");
        }

        return Encoding.UTF8.GetString(memory.Slice(address, length));
    }

    /// <summary>Checks that a text the module passes is inside its memory, before a byte of it is read.</summary>
    /// <param name="function">The function the module called, for the message.</param>
    /// <exception cref="WasmException">The text is not inside the module's memory.</exception>
    public static void Check(ReadOnlySpan<byte> memory, int address, int length, string function)
    {
        if (address < 0 || length < 0 || (long)address + length > memory.Length)
        {
            throw new WasmException($"{function}: a text of {length} bytes at {address} is outside the app's memory.");
        }
    }

    /// <summary>Reads a list of texts the module passes.</summary>
    /// <param name="address">The address of the list: for each text, its address then its length.</param>
    /// <param name="count">How many texts the list has.</param>
    /// <param name="function">The function the module called, for the message.</param>
    /// <exception cref="WasmException">The list or one of its texts is not inside the module's memory, or is too long.</exception>
    public static string[] ReadList(ReadOnlySpan<byte> memory, int address, int count, string function)
    {
        if (count < 0 || count > MaxItems)
        {
            throw new WasmException($"{function}: a list of {count} texts, and the system reads {MaxItems} at most.");
        }

        if (address < 0 || (long)address + (long)count * ItemSize > memory.Length)
        {
            throw new WasmException($"{function}: a list of {count} texts at {address} is outside the app's memory.");
        }

        string[] texts = new string[count];
        for (int i = 0; i < count; i++)
        {
            ReadOnlySpan<byte> item = memory.Slice(address + i * ItemSize, ItemSize);
            texts[i] = Read(memory, BinaryPrimitives.ReadInt32LittleEndian(item), BinaryPrimitives.ReadInt32LittleEndian(item[sizeof(int)..]), function);
        }

        return texts;
    }

    /// <summary>Reads a list of numbers the module passes, 32 bits each.</summary>
    /// <param name="address">The address of the list's first number.</param>
    /// <param name="count">How many numbers the list has.</param>
    /// <param name="function">The function the module called, for the message.</param>
    /// <exception cref="WasmException">The list is not inside the module's memory, or is too long.</exception>
    public static int[] ReadNumbers(ReadOnlySpan<byte> memory, int address, int count, string function)
    {
        if (count < 0 || count > MaxItems)
        {
            throw new WasmException($"{function}: a list of {count} numbers, and the system reads {MaxItems} at most.");
        }

        if (address < 0 || (long)address + ((long)count * sizeof(int)) > memory.Length)
        {
            throw new WasmException($"{function}: a list of {count} numbers at {address} is outside the app's memory.");
        }

        int[] numbers = new int[count];
        for (int i = 0; i < count; i++)
        {
            numbers[i] = BinaryPrimitives.ReadInt32LittleEndian(memory.Slice(address + (i * sizeof(int)), sizeof(int)));
        }

        return numbers;
    }

    /// <summary>Reads the rows of a list the app passes, each laid as the world's "list-row" (<see cref="AppAbi"/>).</summary>
    /// <param name="function">The function the module called, for the message.</param>
    /// <exception cref="WasmException">The list or one of its texts is not inside the app's memory, is too long, or a row has a picture the system does not have.</exception>
    public static ListRow[] ReadRows(ReadOnlySpan<byte> memory, int address, int count, string function)
    {
        if (count < 0 || count > MaxItems)
        {
            throw new WasmException($"{function}: a list of {count} rows, and the system reads {MaxItems} at most.");
        }

        if (address < 0 || (long)address + ((long)count * AppAbi.ListRowSize) > memory.Length)
        {
            throw new WasmException($"{function}: a list of {count} rows at {address} is outside the app's memory.");
        }

        ListRow[] rows = new ListRow[count];
        for (int i = 0; i < count; i++)
        {
            int row = address + (i * AppAbi.ListRowSize);
            int icon = memory[row + AppAbi.ListRowIconOffset];
            if (icon >= AppAbi.RowIcons)
            {
                throw new WasmException($"{function}: a row has the picture {icon}, and the system has {AppAbi.RowIcons}.");
            }

            string[] texts = ReadList(memory, row + AppAbi.ListRowTextsOffset, AppAbi.ListRowTexts, function);
            rows[i] = new ListRow((RowIcon)icon, texts[0], texts[1], texts[2]);
        }

        return rows;
    }

    /// <summary>Reads the rows of a card the app passes, each laid as the world's "card-row" (<see cref="AppAbi"/>).</summary>
    /// <param name="function">The function the module called, for the message.</param>
    /// <exception cref="WasmException">The list or one of its texts is not inside the app's memory, is too long, or a row has a switch in no state.</exception>
    public static AppCardRow[] ReadCardRows(ReadOnlySpan<byte> memory, int address, int count, string function)
    {
        const int SwitchOff = 1;
        const int SwitchOn = 2;

        if (count < 0 || count > MaxCardRows)
        {
            throw new WasmException($"{function}: a card of {count} rows, and the system takes {MaxCardRows} at most.");
        }

        if (address < 0 || (long)address + ((long)count * AppAbi.CardRowSize) > memory.Length)
        {
            throw new WasmException($"{function}: a card of {count} rows at {address} is outside the app's memory.");
        }

        AppCardRow[] rows = new AppCardRow[count];
        for (int i = 0; i < count; i++)
        {
            int row = address + (i * AppAbi.CardRowSize);
            int toggle = memory[row + AppAbi.CardRowSwitchOffset];
            if (toggle > SwitchOn)
            {
                throw new WasmException($"{function}: {toggle} is no state of a row's switch.");
            }

            string[] texts = ReadList(memory, row, AppAbi.CardRowTexts, function);
            rows[i] = new AppCardRow(texts[0], texts[1], toggle < SwitchOff ? null : toggle == SwitchOn);
        }

        return rows;
    }
}
