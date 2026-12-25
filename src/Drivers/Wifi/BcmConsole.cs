using System.Collections.Generic;
using GlieseOS.Drivers.Sdio;

namespace GlieseOS.Drivers.Wifi;

/// <summary>
/// What a running firmware leaves in the chip's memory for its host to read: at the very top,
/// in the place of the length of its settings, the address of a few words (its state, its
/// number, where its console is), and a console, a ring of text it writes as it goes. A
/// firmware that stops says why there, which nothing else of the chip tells.
/// </summary>
internal sealed class BcmConsole
{
    /// <summary>The words the firmware shares: its flags first, the address of its console sixth, its number eighth.</summary>
    private const int SharedLength = 36;
    private const int FlagsAt = 0;
    private const int ConsoleAt = 20;
    private const int NumberAt = 28;

    /// <summary>The console: after two words, where its text is, how long the ring is, and where the next character goes.</summary>
    private const uint LogAt = 8;
    private const int LogLength = 12;
    private const int TextAt = 0;
    private const int RingLengthAt = 4;
    private const int NextAt = 8;

    /// <summary>The longest ring believed, and how much of its end is read.</summary>
    private const uint LongestRing = 64 * 1024;
    private const int ReadLength = 512;

    /// <summary>In the flags: the version of these words (7:0), and that the firmware stopped on a check of its own (9) or on a fault (10).</summary>
    public const uint VersionBits = 0xFF;
    public const uint Asserted = 0x200;
    public const uint Trapped = 0x400;

    private readonly BcmBackplane _bus;
    private readonly uint _top;

    /// <param name="top">The address of the last word of the chip's memory.</param>
    public BcmConsole(BcmBackplane bus, uint top)
    {
        _bus = bus;
        _top = top;
    }

    /// <summary>The last word of the chip's memory as it read.</summary>
    public uint TopWord { get; private set; }

    /// <summary>The firmware's flags and its number, 0 before <see cref="Read"/> found them.</summary>
    public uint Flags { get; private set; }

    public uint FirmwareNumber { get; private set; }

    /// <summary>Whether the firmware replaced the length of its settings with an address: it ran that far.</summary>
    public bool FirmwareRan { get; private set; }

    /// <summary>Reads the firmware's words and the last lines of its console.</summary>
    /// <param name="lines">Where the lines go, the oldest first.</param>
    /// <param name="most">How many of the last lines are kept.</param>
    public SdioStatus Read(List<string> lines, int most)
    {
        byte[] word = new byte[4];
        SdioStatus status = _bus.ReadMemory(_top, word);
        if (status != SdioStatus.Done)
        {
            return status;
        }

        uint shared = Word(word, 0);
        TopWord = shared;
        FirmwareRan = shared != 0 && !BcmSettings.IsLengthToken(shared);
        if (!FirmwareRan)
        {
            return SdioStatus.Done;
        }

        byte[] words = new byte[SharedLength];
        status = _bus.ReadMemory(shared, words);
        if (status != SdioStatus.Done)
        {
            return status;
        }

        Flags = Word(words, FlagsAt);
        FirmwareNumber = Word(words, NumberAt);
        uint console = Word(words, ConsoleAt);
        if (console == 0 || most <= 0)
        {
            return SdioStatus.Done;
        }

        byte[] log = new byte[LogLength];
        status = _bus.ReadMemory(console + LogAt, log);
        if (status != SdioStatus.Done)
        {
            return status;
        }

        uint text = Word(log, TextAt);
        uint ring = Word(log, RingLengthAt);
        uint next = Word(log, NextAt);
        if (text == 0 || ring == 0 || ring > LongestRing || next > ring)
        {
            return SdioStatus.Done;
        }

        // The text before the next character: its last bytes, in whole words of memory, and
        // no further back than the ring's start. What wrapped around is left.
        uint from = next > ReadLength ? next - ReadLength : 0;
        uint first = (text + from) & ~3u;
        int length = (int)((text + next + 3 - first) & ~3u);
        byte[] bytes = new byte[length];
        status = _bus.ReadMemory(first, bytes);
        if (status != SdioStatus.Done)
        {
            return status;
        }

        int start = (int)(text + from - first);
        int end = (int)(text + next - first);
        List<string> all = [];
        System.Text.StringBuilder line = new();
        for (int i = start; i < end; i++)
        {
            char c = (char)bytes[i];
            if (c == '\n')
            {
                if (line.Length > 0)
                {
                    all.Add(line.ToString());
                    line.Clear();
                }
            }
            else if (c >= ' ' && c < 0x7F)
            {
                line.Append(c);
            }
        }

        if (line.Length > 0)
        {
            all.Add(line.ToString());
        }

        // The first line read may have lost its start, when the reading began in its middle.
        int skip = from > 0 && all.Count > 1 ? 1 : 0;
        for (int i = System.Math.Max(skip, all.Count - most); i < all.Count; i++)
        {
            lines.Add(all[i]);
        }

        return SdioStatus.Done;
    }

    private static uint Word(byte[] bytes, int at)
    {
        return bytes[at] | ((uint)bytes[at + 1] << 8) | ((uint)bytes[at + 2] << 16) | ((uint)bytes[at + 3] << 24);
    }
}
