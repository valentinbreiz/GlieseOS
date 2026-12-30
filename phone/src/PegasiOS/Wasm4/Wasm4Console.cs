// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;
using System.Globalization;
using System.Text;
using PegasiOS.Wasm;

namespace PegasiOS.Wasm4;

/// <summary>
/// WASM-4 (wasm4.org), a small game console whose cartridges are WebAssembly modules: a screen
/// of 160 by 160 pixels in four colors, four gamepads, a pointer and 1024 bytes of storage, all
/// reached through 64 KiB of memory and the functions below. The console loads one cartridge
/// and runs it a frame at a time; what shows the screen and reads the buttons is its host's.
/// </summary>
/// <remarks>
/// Not there yet: sound (a tone is accepted and not played), and storage that outlives the
/// console (it is kept in memory).
/// </remarks>
internal sealed class Wasm4Console
{
    /// <summary>The width and the height of the screen in pixels.</summary>
    public const int ScreenSize = 160;

    /// <summary>How many frames a second a cartridge is written for.</summary>
    public const int FramesPerSecond = 60;

    /// <summary>The module name a cartridge imports the console under.</summary>
    private const string ImportModule = "env";

    /// <summary>How many bytes a cartridge can store.</summary>
    private const int DiskCapacity = 1024;

    /// <summary>The longest line a cartridge traces; the rest of a longer one is dropped.</summary>
    private const int MaxTraceLength = 256;

    private const int Opaque = unchecked((int)0xFF000000);

    private readonly IWasmInstance _instance;
    private readonly Action<string>? _trace;
    private readonly bool _hasUpdate;
    private readonly byte[] _disk = new byte[DiskCapacity];
    private int _diskSize;
    private bool _started;

    /// <summary>The palette a cartridge starts with: four greens, light to dark.</summary>
    private static ReadOnlySpan<int> DefaultPalette => [0xe0f8cf, 0x86c06c, 0x306850, 0x071821];

    /// <summary>
    /// Why the cartridge stopped, null while it runs: it trapped, or called the console with
    /// an address outside its memory. A stopped cartridge keeps its last screen.
    /// </summary>
    public string? Fault { get; private set; }

    /// <summary>Loads a cartridge. Its first frame runs with the first <see cref="RunFrame"/>.</summary>
    /// <param name="engine">The WebAssembly engine the cartridge runs in.</param>
    /// <param name="cartridge">The cartridge's .wasm file.</param>
    /// <param name="trace">Receives each line the cartridge traces, from its loading on. Null drops them.</param>
    /// <exception cref="WasmException">
    /// The cartridge is not a valid module, imports something the console does not have, or trapped while it was loaded.
    /// </exception>
    public Wasm4Console(IWasmEngine engine, WasmModule cartridge, Action<string>? trace = null)
    {
        _trace = trace;

        WasmImports imports = new(ImportModule);
        imports.SetMemory("memory", Wasm4Memory.Pages, Reset);

        imports.AddAction("blit", 6, Blit);
        imports.AddAction("blitSub", 9, BlitSub);
        imports.AddAction("line", 4, Line);
        imports.AddAction("hline", 3, HLine);
        imports.AddAction("vline", 3, VLine);
        imports.AddAction("oval", 4, Oval);
        imports.AddAction("rect", 4, Rect);
        imports.AddAction("text", 3, Text);
        imports.AddAction("textUtf8", 4, TextUtf8);
        imports.AddAction("textUtf16", 4, TextUtf16);

        imports.AddAction("tone", 4, Tone);

        imports.AddFunction("diskr", 2, DiskRead);
        imports.AddFunction("diskw", 2, DiskWrite);

        imports.AddAction("trace", 1, TraceText);
        imports.AddAction("traceUtf8", 2, TraceUtf8);
        imports.AddAction("traceUtf16", 2, TraceUtf16);
        imports.AddAction("tracef", 2, TraceFormat);

        // No budget: the engine then runs the cartridge in its fastest interpreter, which
        // counts nothing. A cartridge that never returns from a frame holds the phone.
        _instance = engine.Instantiate(cartridge, WasmLoadOptions.Default, imports);

        // What a WASI toolchain exports to initialize its runtime; not the cartridge's start.
        CallIfExported("_start");
        CallIfExported("_initialize");
        _hasUpdate = _instance.Exports("update");
    }

    /// <summary>
    /// Runs one frame: the cartridge's start the first time, then its update over a cleared
    /// screen, unless the cartridge asked to keep what it drew. Nothing once the cartridge
    /// stopped, which <see cref="Fault"/> then explains.
    /// </summary>
    public void RunFrame()
    {
        if (Fault is not null)
        {
            return;
        }

        try
        {
            if (!_started)
            {
                _started = true;
                CallIfExported("start");
            }

            Span<byte> memory = _instance.Memory;
            if ((memory[Wasm4Memory.SystemFlags] & Wasm4Memory.PreserveFramebuffer) == 0)
            {
                new Wasm4Framebuffer(memory).Clear();
            }

            if (_hasUpdate)
            {
                _instance.Call("update");
            }
        }
        catch (WasmException ex)
        {
            Fault = ex.Message;
        }
    }

    /// <summary>Sets the buttons held on a gamepad, for the frames that follow.</summary>
    /// <param name="player">The gamepad, 0 to 3.</param>
    /// <param name="buttons">The buttons held.</param>
    public void SetGamepad(int player, Wasm4Buttons buttons)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)player, (uint)Wasm4Memory.GamepadCount, nameof(player));

        _instance.Memory[Wasm4Memory.Gamepads + player] = (byte)buttons;
    }

    /// <summary>Sets where the pointer is, in pixels of the console's screen, and whether it presses.</summary>
    /// <param name="x">The pointer's column: it may be off the screen.</param>
    /// <param name="y">The pointer's row.</param>
    /// <param name="pressed">Whether the pointer presses, which a cartridge reads as the left button.</param>
    public void SetPointer(int x, int y, bool pressed)
    {
        Span<byte> memory = _instance.Memory;
        WriteInt16(memory, Wasm4Memory.MouseX, Math.Clamp(x, short.MinValue, short.MaxValue));
        WriteInt16(memory, Wasm4Memory.MouseY, Math.Clamp(y, short.MinValue, short.MaxValue));
        memory[Wasm4Memory.MouseButtons] = (byte)(pressed ? 1 : 0);
    }

    /// <summary>
    /// Copies the screen: <see cref="ScreenSize"/> rows of as many pixels, each the opaque ARGB
    /// color the palette gives it now.
    /// </summary>
    /// <param name="pixels">Where the pixels go, row after row.</param>
    public void ReadScreen(Span<int> pixels)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(pixels.Length, ScreenSize * ScreenSize, nameof(pixels));

        Span<byte> memory = _instance.Memory;
        Span<int> palette = stackalloc int[4];
        for (int i = 0; i < palette.Length; i++)
        {
            palette[i] = Opaque | (ReadInt32(memory, Wasm4Memory.Palette + (i * sizeof(int))) & 0xFFFFFF);
        }

        // A byte is four pixels, the leftmost in its low bits.
        ReadOnlySpan<byte> screen = memory.Slice(Wasm4Memory.Framebuffer, Wasm4Memory.FramebufferLength);
        for (int i = 0; i < screen.Length; i++)
        {
            int four = screen[i];
            int pixel = i * 4;
            pixels[pixel] = palette[four & 0x3];
            pixels[pixel + 1] = palette[(four >> 2) & 0x3];
            pixels[pixel + 2] = palette[(four >> 4) & 0x3];
            pixels[pixel + 3] = palette[four >> 6];
        }
    }

    /// <summary>The state a cartridge finds its memory in: the default palette and draw colors, the pointer off the screen.</summary>
    private static void Reset(Span<byte> memory)
    {
        ReadOnlySpan<int> palette = DefaultPalette;
        for (int i = 0; i < palette.Length; i++)
        {
            WriteInt32(memory, Wasm4Memory.Palette + (i * sizeof(int)), palette[i]);
        }

        memory[Wasm4Memory.DrawColors] = 0x03;
        memory[Wasm4Memory.DrawColors + 1] = 0x12;
        WriteInt16(memory, Wasm4Memory.MouseX, short.MaxValue);
        WriteInt16(memory, Wasm4Memory.MouseY, short.MaxValue);
    }

    private void CallIfExported(string function)
    {
        if (_instance.Exports(function))
        {
            _instance.Call(function);
        }
    }

    // What follows is what a cartridge imports. An address is where something is in the
    // cartridge's memory; one that points outside it stops the cartridge.

    /// <summary>blit(sprite, x, y, width, height, flags)</summary>
    private int Blit(Span<byte> memory, ReadOnlySpan<int> a)
    {
        DrawSprite(memory, "blit", a[0], a[1], a[2], a[3], a[4], 0, 0, a[3], a[5]);
        return 0;
    }

    /// <summary>blitSub(sprite, x, y, width, height, srcX, srcY, stride, flags)</summary>
    private int BlitSub(Span<byte> memory, ReadOnlySpan<int> a)
    {
        DrawSprite(memory, "blitSub", a[0], a[1], a[2], a[3], a[4], a[5], a[6], a[7], a[8]);
        return 0;
    }

    private static void DrawSprite(
        Span<byte> memory, string function, int sprite, int x, int y, int width, int height, int srcX, int srcY, int stride, int flags)
    {
        bool bpp2 = (flags & 1) != 0;
        bool flipX = (flags & 2) != 0;
        bool flipY = (flags & 4) != 0;
        bool rotate = (flags & 8) != 0;

        // The sprite may be on the screen it is drawn to: the reference reads it as it changes.
        ReadOnlySpan<byte> pixels = From(memory, sprite, function);
        new Wasm4Framebuffer(memory).Blit(pixels, x, y, width, height, srcX, srcY, stride, bpp2, flipX, flipY, rotate);
    }

    /// <summary>line(x1, y1, x2, y2)</summary>
    private int Line(Span<byte> memory, ReadOnlySpan<int> a)
    {
        new Wasm4Framebuffer(memory).Line(a[0], a[1], a[2], a[3]);
        return 0;
    }

    /// <summary>hline(x, y, length)</summary>
    private int HLine(Span<byte> memory, ReadOnlySpan<int> a)
    {
        new Wasm4Framebuffer(memory).HLine(a[0], a[1], a[2]);
        return 0;
    }

    /// <summary>vline(x, y, length)</summary>
    private int VLine(Span<byte> memory, ReadOnlySpan<int> a)
    {
        new Wasm4Framebuffer(memory).VLine(a[0], a[1], a[2]);
        return 0;
    }

    /// <summary>oval(x, y, width, height)</summary>
    private int Oval(Span<byte> memory, ReadOnlySpan<int> a)
    {
        new Wasm4Framebuffer(memory).Oval(a[0], a[1], a[2], a[3]);
        return 0;
    }

    /// <summary>rect(x, y, width, height)</summary>
    private int Rect(Span<byte> memory, ReadOnlySpan<int> a)
    {
        new Wasm4Framebuffer(memory).Rect(a[0], a[1], a[2], a[3]);
        return 0;
    }

    /// <summary>text(string, x, y): a string that ends with a zero byte.</summary>
    private int Text(Span<byte> memory, ReadOnlySpan<int> a)
    {
        new Wasm4Framebuffer(memory).Text(From(memory, a[0], "text"), a[1], a[2]);
        return 0;
    }

    /// <summary>textUtf8(string, byteLength, x, y)</summary>
    private int TextUtf8(Span<byte> memory, ReadOnlySpan<int> a)
    {
        new Wasm4Framebuffer(memory).Text(Slice(memory, a[0], a[1], "textUtf8"), a[2], a[3]);
        return 0;
    }

    /// <summary>textUtf16(string, byteLength, x, y)</summary>
    private int TextUtf16(Span<byte> memory, ReadOnlySpan<int> a)
    {
        new Wasm4Framebuffer(memory).TextUtf16(Slice(memory, a[0], a[1], "textUtf16"), a[2], a[3]);
        return 0;
    }

    /// <summary>tone(frequency, duration, volume, flags): accepted and not played, the console has no sound yet.</summary>
    private int Tone(Span<byte> memory, ReadOnlySpan<int> a)
    {
        return 0;
    }

    /// <summary>diskr(destination, size): copies what is stored, the size asked for at most.</summary>
    /// <returns>How many bytes were copied.</returns>
    private int DiskRead(Span<byte> memory, ReadOnlySpan<int> a)
    {
        int count = Math.Min(a[1], _diskSize);
        Span<byte> destination = Slice(memory, a[0], count, "diskr");
        _disk.AsSpan(0, count).CopyTo(destination);
        return count;
    }

    /// <summary>diskw(source, size): replaces what is stored, with <see cref="DiskCapacity"/> bytes at most.</summary>
    /// <returns>How many bytes were stored.</returns>
    private int DiskWrite(Span<byte> memory, ReadOnlySpan<int> a)
    {
        int count = Math.Min(a[1], DiskCapacity);
        ReadOnlySpan<byte> source = Slice(memory, a[0], count, "diskw");
        source.CopyTo(_disk);
        _diskSize = count;
        return count;
    }

    /// <summary>trace(string): a string that ends with a zero byte, a byte a character.</summary>
    private int TraceText(Span<byte> memory, ReadOnlySpan<int> a)
    {
        StringBuilder line = new();
        AppendCString(line, memory, a[0], "trace");
        _trace?.Invoke(line.ToString());
        return 0;
    }

    /// <summary>traceUtf8(string, byteLength)</summary>
    private int TraceUtf8(Span<byte> memory, ReadOnlySpan<int> a)
    {
        ReadOnlySpan<byte> text = Slice(memory, a[0], a[1], "traceUtf8");

        // Cut on bytes: a character cut in two decodes as a replacement character.
        _trace?.Invoke(Encoding.UTF8.GetString(text[..Math.Min(text.Length, MaxTraceLength)]));
        return 0;
    }

    /// <summary>traceUtf16(string, byteLength)</summary>
    private int TraceUtf16(Span<byte> memory, ReadOnlySpan<int> a)
    {
        ReadOnlySpan<byte> text = Slice(memory, a[0], a[1], "traceUtf16");
        StringBuilder line = new();
        for (int i = 0; i + 1 < text.Length && line.Length < MaxTraceLength; i += 2)
        {
            line.Append((char)(text[i] | (text[i + 1] << 8)));
        }

        _trace?.Invoke(line.ToString());
        return 0;
    }

    /// <summary>
    /// tracef(format, arguments): the format of C's printf, cut down to %c, %d, %x, %s, %f and
    /// %%, with the arguments one after the other in memory, 4 bytes each and 8 for %f.
    /// </summary>
    private int TraceFormat(Span<byte> memory, ReadOnlySpan<int> a)
    {
        ReadOnlySpan<byte> format = From(memory, a[0], "tracef");
        int argument = a[1];
        StringBuilder line = new();

        for (int i = 0; i < format.Length && format[i] != 0 && line.Length < MaxTraceLength; i++)
        {
            if (format[i] != '%')
            {
                line.Append((char)format[i]);
                continue;
            }

            // A format that ends on its % is cut there, as the reference cuts it.
            i++;
            if (i >= format.Length || format[i] == 0)
            {
                return 0;
            }

            switch ((char)format[i])
            {
                case '%':
                    line.Append('%');
                    break;
                case 'c':
                    line.Append((char)ReadInt32(Slice(memory, argument, sizeof(int), "tracef"), 0));
                    argument += sizeof(int);
                    break;
                case 'd':
                    line.Append(ReadInt32(Slice(memory, argument, sizeof(int), "tracef"), 0).ToString(CultureInfo.InvariantCulture));
                    argument += sizeof(int);
                    break;
                case 'x':
                    // Signed, as the web runtime writes it: -1 is "-1", not "ffffffff".
                    long hexadecimal = ReadInt32(Slice(memory, argument, sizeof(int), "tracef"), 0);
                    line.Append(hexadecimal < 0 ? "-" : string.Empty);
                    line.Append(Math.Abs(hexadecimal).ToString("x", CultureInfo.InvariantCulture));
                    argument += sizeof(int);
                    break;
                case 's':
                    AppendCString(line, memory, ReadInt32(Slice(memory, argument, sizeof(int), "tracef"), 0), "tracef");
                    argument += sizeof(int);
                    break;
                case 'f':
                    Span<byte> bits = Slice(memory, argument, sizeof(double), "tracef");
                    long value = (uint)ReadInt32(bits, 0) | ((long)ReadInt32(bits, sizeof(int)) << 32);
                    line.Append(BitConverter.Int64BitsToDouble(value).ToString(CultureInfo.InvariantCulture));
                    argument += sizeof(double);
                    break;
                default:
                    line.Append('%').Append((char)format[i]);
                    break;
            }
        }

        _trace?.Invoke(line.ToString());
        return 0;
    }

    /// <summary>Appends the string at an address, a byte a character, up to its zero byte.</summary>
    private static void AppendCString(StringBuilder line, Span<byte> memory, int address, string function)
    {
        ReadOnlySpan<byte> text = From(memory, address, function);
        for (int i = 0; i < text.Length && text[i] != 0 && line.Length < MaxTraceLength; i++)
        {
            line.Append((char)text[i]);
        }
    }

    /// <summary>The cartridge's memory from an address to its end.</summary>
    /// <exception cref="WasmException">The address is outside the memory.</exception>
    private static Span<byte> From(Span<byte> memory, int address, string function)
    {
        if ((uint)address > (uint)memory.Length)
        {
            throw new WasmException($"{function} was given the address {address}, outside the cartridge's memory.");
        }

        return memory[address..];
    }

    /// <summary>A run of bytes of the cartridge's memory.</summary>
    /// <exception cref="WasmException">The run does not lie inside the memory.</exception>
    private static Span<byte> Slice(Span<byte> memory, int address, int length, string function)
    {
        if ((uint)address > (uint)memory.Length || (uint)length > (uint)(memory.Length - address))
        {
            throw new WasmException($"{function} was given {length} bytes at the address {address}, outside the cartridge's memory.");
        }

        return memory.Slice(address, length);
    }

    private static int ReadInt32(ReadOnlySpan<byte> memory, int address)
    {
        return memory[address] | (memory[address + 1] << 8) | (memory[address + 2] << 16) | (memory[address + 3] << 24);
    }

    private static void WriteInt32(Span<byte> memory, int address, int value)
    {
        memory[address] = (byte)value;
        memory[address + 1] = (byte)(value >> 8);
        memory[address + 2] = (byte)(value >> 16);
        memory[address + 3] = (byte)(value >> 24);
    }

    private static void WriteInt16(Span<byte> memory, int address, int value)
    {
        memory[address] = (byte)value;
        memory[address + 1] = (byte)(value >> 8);
    }
}
