using System.Collections.Generic;
using GlieseOS.Drivers;
using GlieseOS.Drivers.Interrupts;

namespace GlieseOS.Tests;

/// <summary>
/// The reading of the interrupt controller against registers that hold what a Pixel Watch 3's
/// did, as its face showed them, and against ones a kernel has set up: a processor's own lines
/// are in the distributor in the first case and in its frame in the second.
/// </summary>
internal static class InterruptChecks
{
    /// <summary>What the watch's controller said of itself: a GICv3 of 672 lines.</summary>
    private const uint WatchIdentity = 0x3B;
    private const uint WatchType = 0x7904F4;
    private const uint WatchLines = 672;

    /// <summary>The control register of a controller the kernel has set up: the routing by affinity and the kernel's group.</summary>
    private const uint SetUp = 0x12;

    private const uint Control = 0x0000;
    private const uint Type = 0x0004;
    private const uint SetEnable = 0x0100;
    private const uint SetPending = 0x0200;
    private const uint Identity2 = 0xFFE8;

    /// <summary>A processor's frames, its type and affinity in them, and its lines switched on and waiting.</summary>
    private const uint FramesLength = 0x20000;
    private const uint FrameType = 0x0008;
    private const uint FrameAffinity = 0x000C;
    private const uint FrameLastBit = 1u << 4;
    private const uint FrameEnable = 0x10100;
    private const uint FramePending = 0x10200;
    private const int Processors = 4;

    /// <summary>The two lines the kernel's timer may hold up: the watch's tree says one, its UEFI's tables the other.</summary>
    private const int TreeTimerLine = 18;
    private const int TableTimerLine = 30;

    /// <summary>The shared line that waited on the watch.</summary>
    private const int WatchSharedLine = 448;

    public static void Run()
    {
        AsTheWatchWasRead();
        SetUpByTheKernel();
        NotSetUpWithALineWaiting();
        NotAGicV3();
    }

    private static void AsTheWatchWasRead()
    {
        Check.Case("The interrupt controller as the watch's was read: nothing on, the routing off");
        (GicV3Probe probe, Memory distributor, Memory frames, ListLog log) = Controller(control: 0);
        distributor.Set(SetPending + (WatchSharedLine / 32 * 4), 1u << (WatchSharedLine % 32));
        Check.Null(probe.Read(), "it is read to its last frame");
        Check.Equal(WatchLines, probe.Lines, "its type says 672 lines");
        Check.Equal(Processors, probe.Frames.Count, "four processors have frames");
        Check.Equal(0, probe.SharedEnabled, "no shared line is on");
        Check.Equal(1, probe.SharedPending, "one shared line waits");
        Check.Equal(WatchSharedLine, probe.FirstSharedPending, "it is line 448");
        Check.That(!probe.RoutesByAffinity, "the routing by affinity is off");
        Check.That(log.Mentions("gic: own on 0 waiting 0"), "a stage says what the distributor holds of lines 0 to 31");
        Check.Equal(0, distributor.Writes + frames.Writes, "nothing is written");
    }

    private static void SetUpByTheKernel()
    {
        Check.Case("The interrupt controller set up by the kernel: the frame holds the processor's lines");
        (GicV3Probe probe, Memory distributor, Memory frames, _) = Controller(SetUp);
        frames.Set(FrameEnable, 1u << TableTimerLine);
        frames.Set(FramePending, 1u << TreeTimerLine);
        Check.Null(probe.Read(), "it is read to its last frame");
        Check.That(probe.RoutesByAffinity, "the routing by affinity is on");
        Check.Equal("30", GicV3Probe.LinesOf(probe.LinesEnabled), "the line the kernel switched on is the frame's");
        Check.Equal("18", GicV3Probe.LinesOf(probe.LinesPending), "the line that waits is the frame's");
        Check.Equal(0, distributor.Writes + frames.Writes, "nothing is written");
    }

    private static void NotSetUpWithALineWaiting()
    {
        Check.Case("The routing off and a processor's line waiting: the distributor holds it");
        (GicV3Probe probe, Memory distributor, Memory frames, ListLog log) = Controller(control: 0);
        distributor.Set(SetEnable, 0xFFFF);
        distributor.Set(SetPending, 1u << TreeTimerLine);
        Check.Null(probe.Read(), "it is read to its last frame");
        Check.Equal("0-15", GicV3Probe.LinesOf(probe.LinesEnabled), "the lines switched on are the distributor's");
        Check.Equal("18", GicV3Probe.LinesOf(probe.LinesPending), "the line that waits is the distributor's");
        Check.Equal(0, probe.SharedEnabled + probe.SharedPending, "neither is counted among the shared lines");
        Check.That(log.Mentions("gic: own on FFFF waiting 40000"), "a stage says so");
        Check.Equal(0, distributor.Writes + frames.Writes, "nothing is written");
    }

    private static void NotAGicV3()
    {
        Check.Case("A controller of another kind is left alone");
        (GicV3Probe probe, Memory distributor, Memory frames, _) = Controller(control: 0);
        distributor.Set(Identity2, 0x2B);
        Check.Fails(probe.Read(), "not a GICv3", "the reading stops at the identity");
        Check.Equal(1, distributor.Reads, "one register was read");
        Check.Equal(0, frames.Reads, "no frame was");
    }

    private static (GicV3Probe Probe, Memory Distributor, Memory Frames, ListLog Log) Controller(uint control)
    {
        Memory distributor = new();
        distributor.Set(Identity2, WatchIdentity);
        distributor.Set(Type, WatchType);
        distributor.Set(Control, control);
        Memory frames = new();
        for (uint i = 0; i < Processors; i++)
        {
            frames.Set((i * FramesLength) + FrameType, i == Processors - 1 ? FrameLastBit : 0);
            frames.Set((i * FramesLength) + FrameAffinity, i);
        }

        ListLog log = new();
        return (new GicV3Probe(distributor, frames, Processors * FramesLength, log), distributor, frames, log);
    }

    /// <summary>Registers that keep what they are given, read 0 elsewhere, and count who comes.</summary>
    private sealed class Memory : IRegisters
    {
        private readonly Dictionary<uint, uint> _values = [];

        public int Reads { get; private set; }

        public int Writes { get; private set; }

        public void Set(uint offset, uint value)
        {
            _values[offset] = value;
        }

        public uint Read32(uint offset)
        {
            Reads++;
            return _values.GetValueOrDefault(offset);
        }

        public void Write32(uint offset, uint value)
        {
            Writes++;
        }
    }
}
