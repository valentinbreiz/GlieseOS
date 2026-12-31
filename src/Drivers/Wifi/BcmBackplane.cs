using System;
using GlieseOS.Drivers.Sdio;

namespace GlieseOS.Drivers.Wifi;

/// <summary>
/// The chip's own bus, reached through function 1 of its SDIO card: a window of 32 KiB that
/// three registers of the function place anywhere on that bus. The chip's registers and its
/// memory are both read and written through it.
/// <para>
/// The window is kept where the last register was, and moved only for a register outside it.
/// Memory is reached by moving the window each time, without that being remembered, and the
/// window is put back where the registers left it once the bytes have moved: the watch's own
/// kernel does both that way.
/// </para>
/// </summary>
internal sealed class BcmBackplane
{
    /// <summary>The function that reaches the chip's bus.</summary>
    public const uint Function = 1;

    /// <summary>Where the window is set: bit 15 of its address, then bits 23:16, then 31:24.</summary>
    private const uint WindowLow = 0x1000A;
    private const uint WindowMiddle = 0x1000B;
    private const uint WindowHigh = 0x1000C;
    private const uint WindowLowBits = 0x80;

    /// <summary>What is left of an address under the window, the window's length, and the flag that asks for 32-bit accesses.</summary>
    private const uint InWindow = 0x7FFF;
    private const uint WindowLength = 0x8000;
    private const uint WholeWords = 0x8000;

    /// <summary>How many times the card is told to stop a command that failed.</summary>
    private const int AbortTries = 5;

    private readonly SdioCard _card;

    private uint _window;
    private bool _windowSet;

    public BcmBackplane(SdioCard card)
    {
        _card = card;
    }

    /// <summary>Where the window was last put for a register, 0 before the first.</summary>
    public uint Window => _window;

    /// <summary>
    /// Reads a 32-bit register of the chip's bus, again when the controller never said the
    /// command was done, as the card's own registers are.
    /// </summary>
    public SdioStatus Read32(uint address, out uint value)
    {
        value = 0;
        SdioStatus status = UseWindow(address);
        if (status != SdioStatus.Done)
        {
            return status;
        }

        Span<byte> bytes = stackalloc byte[4];
        status = Aborted(_card.ReadBytes(Function, (address & InWindow) | WholeWords, bytes));
        for (int again = 0; again < SdioCard.TimesAgain && status == SdioStatus.HostStuck; again++)
        {
            status = Aborted(_card.ReadBytes(Function, (address & InWindow) | WholeWords, bytes));
        }

        if (status == SdioStatus.Done)
        {
            value = bytes[0] | ((uint)bytes[1] << 8) | ((uint)bytes[2] << 16) | ((uint)bytes[3] << 24);
        }

        return status;
    }

    /// <summary>Writes a 32-bit register of the chip's bus.</summary>
    public SdioStatus Write32(uint address, uint value)
    {
        SdioStatus status = UseWindow(address);
        if (status != SdioStatus.Done)
        {
            return status;
        }

        Span<byte> bytes = [(byte)value, (byte)(value >> 8), (byte)(value >> 16), (byte)(value >> 24)];
        return Aborted(_card.Write(Function, (address & InWindow) | WholeWords, bytes));
    }

    /// <summary>Writes the low 16 bits of a register of the chip's bus, as a 16-bit access.</summary>
    public SdioStatus Write16(uint address, ushort value)
    {
        SdioStatus status = UseWindow(address);
        if (status != SdioStatus.Done)
        {
            return status;
        }

        Span<byte> bytes = [(byte)value, (byte)(value >> 8)];
        return Aborted(_card.Write(Function, address & InWindow, bytes));
    }

    /// <summary>Reads the chip's memory.</summary>
    /// <param name="data">Where the bytes go: a multiple of four of them.</param>
    /// <exception cref="ArgumentException">The length is not a multiple of four.</exception>
    public SdioStatus ReadMemory(uint address, Span<byte> data)
    {
        if (data.Length % 4 != 0)
        {
            throw new ArgumentException("Memory is read four bytes at a time.", nameof(data));
        }

        return MoveMemory(address, data, ReadOnlySpan<byte>.Empty);
    }

    /// <summary>Writes the chip's memory. A length that is not a multiple of four is filled up with zeros.</summary>
    public SdioStatus WriteMemory(uint address, ReadOnlySpan<byte> data)
    {
        if (data.Length % 4 == 0)
        {
            return MoveMemory(address, Span<byte>.Empty, data);
        }

        byte[] whole = new byte[(data.Length + 3) & ~3];
        data.CopyTo(whole);
        return MoveMemory(address, Span<byte>.Empty, whole);
    }

    private SdioStatus MoveMemory(uint address, Span<byte> received, ReadOnlySpan<byte> sent)
    {
        bool writes = sent.Length > 0;
        int left = writes ? sent.Length : received.Length;
        int at = 0;
        SdioStatus status = SdioStatus.Done;

        // Each piece ends where the window does.
        while (left > 0 && status == SdioStatus.Done)
        {
            uint inWindow = address & InWindow;
            int length = (int)Math.Min((uint)left, WindowLength - inWindow);
            status = SetWindow(address);
            if (status == SdioStatus.Done)
            {
                status = writes
                    ? _card.Write(Function, inWindow | WholeWords, sent.Slice(at, length))
                    : _card.Read(Function, inWindow | WholeWords, received.Slice(at, length));
            }

            left -= length;
            at += length;
            address += (uint)length;
        }

        // The window goes back to where the registers have it, whatever happened.
        SdioStatus back = SetWindow(_window);
        return status != SdioStatus.Done ? status : back;
    }

    /// <summary>
    /// After a register's command failed, tells the card to stop it, as the watch's own
    /// kernel does for a register (and not for memory), a few times until the card takes it.
    /// </summary>
    /// <returns>The status given: the register was not read or written either way.</returns>
    private SdioStatus Aborted(SdioStatus status)
    {
        for (int i = 0; i < AbortTries && status != SdioStatus.Done; i++)
        {
            if (_card.Abort(Function) == SdioStatus.Done)
            {
                break;
            }
        }

        return status;
    }

    /// <summary>Moves the window for a register, when the register is not in it.</summary>
    private SdioStatus UseWindow(uint address)
    {
        uint window = address & ~InWindow;
        if (_windowSet && window == _window)
        {
            return SdioStatus.Done;
        }

        SdioStatus status = SetWindow(window);
        if (status == SdioStatus.Done)
        {
            _window = window;
            _windowSet = true;
        }
        else
        {
            // Where the window is now is not known: the next register sets it again.
            _windowSet = false;
        }

        return status;
    }

    private SdioStatus SetWindow(uint address)
    {
        SdioStatus status = _card.WriteByte(Function, WindowLow, (byte)((address >> 8) & WindowLowBits));
        if (status == SdioStatus.Done)
        {
            status = _card.WriteByte(Function, WindowMiddle, (byte)(address >> 16));
        }

        if (status == SdioStatus.Done)
        {
            status = _card.WriteByte(Function, WindowHigh, (byte)(address >> 24));
        }

        return status;
    }
}
