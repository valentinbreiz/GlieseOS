using System;
using GlieseOS.Drivers.Sdio;

namespace GlieseOS.Drivers.Wifi;

/// <summary>
/// The watch's WiFi chip, a Broadcom (now Synaptics) 4381, as far as it goes without its
/// firmware: reached through function 1 of its SDIO card, which is a window on the chip's
/// own bus, and asked what it is.
/// <para>
/// The chip keeps its clock off until asked: its registers are read once it says the clock
/// is there. Its first register, at the start of that bus, holds its number.
/// </para>
/// </summary>
internal sealed class Bcm4381
{
    /// <summary>The maker every card of this family names.</summary>
    public const ushort Vendor = 0x02D0;

    /// <summary>The number the chip reads of itself.</summary>
    public const uint Number = 0x4381;

    /// <summary>The function that reaches the chip's own bus, and the length of the blocks it is given.</summary>
    private const uint BusFunction = 1;
    private const uint BusBlockLength = 64;

    /// <summary>Where the window on the chip's bus is set: bit 15 of its address, then bits 23:16, then 31:24.</summary>
    private const uint WindowLow = 0x1000A;
    private const uint WindowMiddle = 0x1000B;
    private const uint WindowHigh = 0x1000C;
    private const uint WindowLowBits = 0x80;

    /// <summary>What is left of an address under the window, and the flag that asks for all 32 bits of a register.</summary>
    private const uint InWindow = 0x7FFF;
    private const uint WholeRegister = 0x8000;

    /// <summary>The chip's clock: what is asked of it, and what it says is there.</summary>
    private const uint ClockRegister = 0x1000E;
    private const byte ForceSlowClock = 0x01;
    private const byte AskSlowClock = 0x08;
    private const byte NoClockRequests = 0x20;
    private const byte SlowClockThere = 0x40;
    private const byte FastClockThere = 0x80;
    private const byte ClockThere = SlowClockThere | FastClockThere;

    /// <summary>The chip's own pull-ups on the card's lines, turned off: the SoC's pins have theirs.</summary>
    private const uint PullUpRegister = 0x1000F;

    /// <summary>The start of the chip's bus, where its first register says what it is.</summary>
    private const uint FirstRegister = 0x18000000;
    private const uint NumberBits = 0xFFFF;
    private const int RevisionShift = 16;
    private const int PackageShift = 20;
    private const uint NibbleBits = 0xF;

    /// <summary>How long the chip is given to start its clock, how often it is asked, and the time the clock then takes.</summary>
    private const uint ClockWaitMicroseconds = 1500000;
    private const uint ClockStepMicroseconds = 1000;
    private const uint ClockSettleMicroseconds = 65;

    private readonly SdioCard _card;
    private readonly IDelay _delay;
    private readonly IDriverLog _log;

    public Bcm4381(SdioCard card, IDelay delay, IDriverLog log)
    {
        _card = card;
        _delay = delay;
        _log = log;
    }

    /// <summary>The chip's first register as it read, 0 before <see cref="Start"/>.</summary>
    public uint Identity { get; private set; }

    /// <summary>The chip's number, its revision and its package, from that register.</summary>
    public uint ChipNumber => Identity & NumberBits;

    public uint Revision => (Identity >> RevisionShift) & NibbleBits;

    public uint Package => (Identity >> PackageShift) & NibbleBits;

    /// <summary>What the chip's clock register read once its clock was there.</summary>
    public byte ClockState { get; private set; }

    /// <summary>Reaches the chip and reads what it is.</summary>
    /// <returns>Null when it is the watch's chip, else the step that did not pass.</returns>
    public string? Start()
    {
        // The watch's own kernel sets the function's block length before it turns it on.
        _log.Stage("bcm: function 1");
        SdioStatus status = _card.SetBlockLength(BusFunction, BusBlockLength);
        if (status != SdioStatus.Done)
        {
            return $"function 1's block length failed ({status})";
        }

        string? failure = _card.EnableFunction(BusFunction);
        if (failure is not null)
        {
            return failure;
        }

        // The clock is asked for with the chip's own requests held off, as the watch's own
        // kernel does before it reads anything of the chip.
        _log.Stage("bcm: clock");
        const byte asked = NoClockRequests | AskSlowClock;
        status = _card.WriteByte(BusFunction, ClockRegister, asked);
        byte clock = 0;
        if (status == SdioStatus.Done)
        {
            status = _card.ReadByte(BusFunction, ClockRegister, out clock);
        }

        if (status != SdioStatus.Done)
        {
            return $"the chip's clock register failed ({status})";
        }

        if ((clock & ~ClockThere) != asked)
        {
            return $"the chip's clock register reads {clock:X}";
        }

        for (uint waited = 0; (clock & ClockThere) == 0 && waited <= ClockWaitMicroseconds; waited += ClockStepMicroseconds)
        {
            _delay.Wait(ClockStepMicroseconds);
            status = _card.ReadByte(BusFunction, ClockRegister, out clock);
            if (status != SdioStatus.Done)
            {
                return $"the chip's clock register failed ({status})";
            }
        }

        if ((clock & ClockThere) == 0)
        {
            return $"the chip's clock never starts ({clock:X})";
        }

        ClockState = clock;
        status = _card.WriteByte(BusFunction, ClockRegister, NoClockRequests | ForceSlowClock);
        _delay.Wait(ClockSettleMicroseconds);
        if (status == SdioStatus.Done)
        {
            status = _card.WriteByte(BusFunction, PullUpRegister, 0);
        }

        if (status != SdioStatus.Done)
        {
            return $"the chip's clock did not take ({status})";
        }

        _log.Stage($"bcm: clock {clock:X}, reading");
        status = ReadRegister(FirstRegister, out uint identity);
        if (status != SdioStatus.Done)
        {
            return $"the chip's first register failed ({status})";
        }

        Identity = identity;
        _log.Stage($"bcm: chip {identity:X}");
        return ChipNumber == Number ? null : $"not the watch's chip ({identity:X})";
    }

    /// <summary>Reads a 32-bit register of the chip's own bus.</summary>
    private SdioStatus ReadRegister(uint address, out uint value)
    {
        value = 0;
        SdioStatus status = _card.WriteByte(BusFunction, WindowLow, (byte)((address >> 8) & WindowLowBits));
        if (status == SdioStatus.Done)
        {
            status = _card.WriteByte(BusFunction, WindowMiddle, (byte)(address >> 16));
        }

        if (status == SdioStatus.Done)
        {
            status = _card.WriteByte(BusFunction, WindowHigh, (byte)(address >> 24));
        }

        if (status != SdioStatus.Done)
        {
            return status;
        }

        Span<byte> bytes = stackalloc byte[4];
        status = _card.ReadBytes(BusFunction, (address & InWindow) | WholeRegister, bytes);
        if (status == SdioStatus.Done)
        {
            value = bytes[0] | ((uint)bytes[1] << 8) | ((uint)bytes[2] << 16) | ((uint)bytes[3] << 24);
        }

        return status;
    }
}
