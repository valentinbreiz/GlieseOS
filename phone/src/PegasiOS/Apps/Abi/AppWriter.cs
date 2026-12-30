// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;
using System.Buffers.Binary;
using System.Text;
using PegasiOS.Wasm;

namespace PegasiOS.Apps.Abi;

/// <summary>
/// Writes what the system returns to an app when it is more than a number: a text, a list.
/// It goes into the app's own memory, in room the app allocates: the kernel calls the
/// allocator the module exports, from inside the function the app called, and the app frees
/// the room once it has read it.
/// <para>
/// The allocator is the app's code: every address it answers is checked against the app's
/// memory before a byte is written there, and the memory is asked for again after each call,
/// which may have grown it.
/// </para>
/// </summary>
internal sealed class AppWriter
{
    private IWasmInstance? _instance;

    /// <summary>The app's module, once it is loaded.</summary>
    public void Bind(IWasmInstance instance)
    {
        _instance = instance;
    }

    /// <summary>Has the app allocate room in its memory.</summary>
    /// <param name="alignment">What the address must be a multiple of.</param>
    /// <param name="size">How many bytes.</param>
    /// <param name="function">The function the app called, for the message.</param>
    /// <returns>The address of the room.</returns>
    /// <exception cref="WasmException">The app's allocator trapped, or answered an address that is not room for that.</exception>
    public int Allocate(int alignment, int size, string function)
    {
        IWasmInstance instance = _instance ?? throw new WasmException($"{function}: the app is not loaded yet.");
        int address = instance.Call(AppAbi.Allocate, 0, 0, alignment, size);
        if (size > 0 && (address <= 0 || address % alignment != 0 || (long)address + size > instance.Memory.Length))
        {
            throw new WasmException($"{function}: the app's allocator answered {address} for {size} bytes.");
        }

        return address;
    }

    /// <summary>
    /// Checks that the app's memory holds the room a function is about to write a record in,
    /// before the function does anything else.
    /// </summary>
    /// <exception cref="WasmException">The room is not inside the app's memory.</exception>
    public void Require(int address, int length, string function)
    {
        Range(address, length, function);
    }

    public void WriteInt32(int address, int value, string function)
    {
        BinaryPrimitives.WriteInt32LittleEndian(Range(address, sizeof(int), function), value);
    }

    public void WriteInt64(int address, long value, string function)
    {
        BinaryPrimitives.WriteInt64LittleEndian(Range(address, sizeof(long), function), value);
    }

    /// <summary>Writes a byte: the case of an enum, which a record holds as its place in the enum.</summary>
    public void WriteByte(int address, byte value, string function)
    {
        Range(address, 1, function)[0] = value;
    }

    public void WriteBoolean(int address, bool value, string function)
    {
        Range(address, 1, function)[0] = (byte)(value ? 1 : 0);
    }

    /// <summary>Writes a text into room the app allocates for it, and its address and length where the app expects them.</summary>
    /// <param name="address">Where the text's address goes; its length in bytes goes 4 bytes after.</param>
    public void WriteText(int address, string text, string function)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        int room = Allocate(1, bytes.Length, function);
        if (bytes.Length > 0)
        {
            bytes.CopyTo(Range(room, bytes.Length, function));
        }

        WriteList(address, room, bytes.Length, function);
    }

    /// <summary>Writes where a list is and how many elements it has, where the app expects them.</summary>
    /// <param name="address">Where the list's address goes; its count goes 4 bytes after.</param>
    public void WriteList(int address, int list, int count, string function)
    {
        WriteInt32(address, list, function);
        WriteInt32(address + sizeof(int), count, function);
    }

    /// <summary>A part of the app's memory as it is now, checked to be inside it.</summary>
    private Span<byte> Range(int address, int length, string function)
    {
        IWasmInstance instance = _instance ?? throw new WasmException($"{function}: the app is not loaded yet.");
        Span<byte> memory = instance.Memory;
        if (address < 0 || (long)address + length > memory.Length)
        {
            throw new WasmException($"{function}: {length} bytes at {address} are outside the app's memory.");
        }

        return memory.Slice(address, length);
    }
}
