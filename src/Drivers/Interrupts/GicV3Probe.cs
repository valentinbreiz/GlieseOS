using System;
using System.Collections.Generic;
using System.Text;

namespace GlieseOS.Drivers.Interrupts;

/// <summary>
/// What an interrupt controller of the GICv3 kind holds when the drivers start, read and
/// never written. A build made to find out why the kernel gets no interrupt on the watch runs
/// it (<c>-p:InterruptProbe=true</c>). The kernel arms its timer before the drivers start, so
/// the line that timer holds up is among the waiting lines of its processor's frame whatever
/// its number, and the lines that are switched on say what the kernel or the firmware set.
/// <para>
/// A processor's own lines, 0 to 31, are held in one of two places. With the routing by
/// affinity on they are in its frame; with it off, as the watch's UEFI leaves it, the frame
/// reads 0 whatever the lines do and the distributor holds them. Both are read, and
/// <see cref="LinesPending"/> and <see cref="LinesEnabled"/> give the one that counts.
/// </para>
/// <para>
/// A stage is named before each block is touched: a read that stops the machine is then the
/// last line on the panel.
/// </para>
/// </summary>
internal sealed class GicV3Probe
{
    /// <summary>The length of one processor's frames: its own page of 64 KiB and the page of its lines.</summary>
    public const uint FramesLength = 0x20000;

    /// <summary>The most processors whose frames are read.</summary>
    public const int MostProcessors = 4;

    // The distributor's registers.
    private const uint Control = 0x0000;
    private const uint Type = 0x0004;
    private const uint SetEnable = 0x0100;
    private const uint SetPending = 0x0200;
    private const uint Identity2 = 0xFFE8;

    /// <summary>In the control register: the lines are routed by affinity, and a processor's own are in its frame.</summary>
    private const uint RoutingByAffinity = 1u << 4;

    /// <summary>Where the identity register holds the architecture's revision, and the first revision that is a GICv3.</summary>
    private const int RevisionShift = 4;
    private const uint RevisionMask = 0xF;
    private const uint FirstRevision = 3;

    /// <summary>The type register counts the lines in groups of 32, less one; no distributor has a line past 1019.</summary>
    private const uint LineGroupsMask = 0x1F;
    private const uint LinesAGroup = 32;
    private const uint MostLines = 1020;
    private const uint RegisterBytes = 4;

    // A processor's own page.
    private const uint FrameType = 0x0008;
    private const uint FrameAffinity = 0x000C;
    private const uint FrameWaker = 0x0014;

    /// <summary>In a frame's type: the frame is the last one, and the processor has two more pages after these two.</summary>
    private const uint FrameIsLast = 1u << 4;
    private const uint FrameHasVirtualPages = 1u << 1;

    // The page of a processor's lines, which follows its own page.
    private const uint LinesPage = 0x10000;
    private const uint LineGroup = 0x0080;
    private const uint LineSetEnable = 0x0100;
    private const uint LineSetPending = 0x0200;
    private const uint LineSetActive = 0x0300;
    private const uint LinePrioritiesFrom16 = 0x0410;
    private const uint LinePrioritiesFrom28 = 0x041C;
    private const uint LineConfiguration = 0x0C04;

    private readonly IRegisters _distributor;
    private readonly IRegisters _processors;
    private readonly ulong _processorsLength;
    private readonly IDriverLog _log;
    private readonly List<GicV3Frame> _frames = [];

    /// <param name="distributor">The distributor's registers.</param>
    /// <param name="processors">The processors' frames, the first processor's first.</param>
    /// <param name="processorsLength">How many bytes of frames there are: nothing is read past them.</param>
    public GicV3Probe(IRegisters distributor, IRegisters processors, ulong processorsLength, IDriverLog log)
    {
        _distributor = distributor;
        _processors = processors;
        _processorsLength = processorsLength;
        _log = log;
    }

    /// <summary>The distributor's second identity register: 3B on a GICv3.</summary>
    public uint Identity { get; private set; }

    /// <summary>The distributor's control register: bits 0 and 1 let its groups through, bit 4 is the routing by affinity, bit 6 is set where there is one security state.</summary>
    public uint ControlAtStart { get; private set; }

    /// <summary>The distributor's type register, and the lines it says the controller has.</summary>
    public uint TypeAtStart { get; private set; }
    public uint Lines { get; private set; }

    /// <summary>How many of the lines shared between the processors are switched on, and how many wait.</summary>
    public int SharedEnabled { get; private set; }
    public int SharedPending { get; private set; }

    /// <summary>The first shared line that is switched on, and the first that waits; -1 when there is none.</summary>
    public int FirstSharedEnabled { get; private set; } = -1;
    public int FirstSharedPending { get; private set; } = -1;

    /// <summary>The distributor's own registers for lines 0 to 31, a bit a line: they read 0 where the routing by affinity is on.</summary>
    public uint DistributorEnabled { get; private set; }
    public uint DistributorPending { get; private set; }

    /// <summary>Whether the lines were routed by affinity when the controller was read.</summary>
    public bool RoutesByAffinity => (ControlAtStart & RoutingByAffinity) != 0;

    /// <summary>The first processor's own lines that are switched on and that wait, from the place that holds them.</summary>
    public uint LinesEnabled => RoutesByAffinity ? _frames[0].Enabled : DistributorEnabled;
    public uint LinesPending => RoutesByAffinity ? _frames[0].Pending : DistributorPending;

    /// <summary>The processors' frames that were read, the first processor's first.</summary>
    public IReadOnlyList<GicV3Frame> Frames => _frames;

    /// <summary>Reads the controller. Thread context.</summary>
    /// <returns>Null once every frame is read; else why nothing past the identity was.</returns>
    public string? Read()
    {
        _log.Stage($"gic: identity at {Identity2:X}");
        Identity = _distributor.Read32(Identity2);
        if (((Identity >> RevisionShift) & RevisionMask) < FirstRevision)
        {
            return $"not a GICv3 ({Identity:X})";
        }

        _log.Stage($"gic: distributor, {Identity:X}");
        ControlAtStart = _distributor.Read32(Control);
        TypeAtStart = _distributor.Read32(Type);
        Lines = Math.Min(MostLines, LinesAGroup * ((TypeAtStart & LineGroupsMask) + 1));
        _log.Stage($"gic: control {ControlAtStart:X} type {TypeAtStart:X}");
        DistributorEnabled = _distributor.Read32(SetEnable);
        DistributorPending = _distributor.Read32(SetPending);
        _log.Stage($"gic: own on {DistributorEnabled:X} waiting {DistributorPending:X}");
        for (uint first = LinesAGroup; first < Lines; first += LinesAGroup)
        {
            uint offset = first / LinesAGroup * RegisterBytes;
            uint enabled = _distributor.Read32(SetEnable + offset);
            uint pending = _distributor.Read32(SetPending + offset);
            SharedEnabled += Count(enabled);
            SharedPending += Count(pending);
            if (FirstSharedEnabled < 0 && enabled != 0)
            {
                FirstSharedEnabled = (int)first + Lowest(enabled);
            }

            if (FirstSharedPending < 0 && pending != 0)
            {
                FirstSharedPending = (int)first + Lowest(pending);
            }
        }

        _log.Stage($"gic: shared on {SharedEnabled} waiting {SharedPending} of {Lines}");
        uint at = 0;
        while (_frames.Count < MostProcessors && at + FramesLength <= _processorsLength)
        {
            int index = _frames.Count;
            _log.Stage($"gic: frame {index} at {at:X}");
            uint type = _processors.Read32(at + FrameType);
            uint affinity = _processors.Read32(at + FrameAffinity);
            uint waker = _processors.Read32(at + FrameWaker);
            _log.Stage($"gic: frame {index} is {affinity:X} {type:X} {waker:X}");
            uint lines = at + LinesPage;
            GicV3Frame frame = new()
            {
                Type = type,
                Affinity = affinity,
                Waker = waker,
                Group = _processors.Read32(lines + LineGroup),
                Enabled = _processors.Read32(lines + LineSetEnable),
                Pending = _processors.Read32(lines + LineSetPending),
                Active = _processors.Read32(lines + LineSetActive),
                PrioritiesFrom16 = _processors.Read32(lines + LinePrioritiesFrom16),
                PrioritiesFrom28 = _processors.Read32(lines + LinePrioritiesFrom28),
                Configuration = _processors.Read32(lines + LineConfiguration),
            };
            _frames.Add(frame);
            _log.Stage($"gic: frame {index} on {frame.Enabled:X} waiting {frame.Pending:X} active {frame.Active:X}");
            _log.Stage($"gic: frame {index} group {frame.Group:X} pri {frame.PrioritiesFrom16:X} {frame.PrioritiesFrom28:X} cfg {frame.Configuration:X}");
            if ((type & FrameIsLast) != 0)
            {
                break;
            }

            at += (type & FrameHasVirtualPages) != 0 ? 2 * FramesLength : FramesLength;
        }

        return null;
    }

    /// <summary>The lines a register has a bit set for, as their numbers: "18", "0-15 23", or "none".</summary>
    public static string LinesOf(uint bits)
    {
        if (bits == 0)
        {
            return "none";
        }

        StringBuilder text = new();
        for (int line = 0; line < LinesAGroup; line++)
        {
            if ((bits & (1u << line)) == 0)
            {
                continue;
            }

            int last = line;
            while (last + 1 < LinesAGroup && (bits & (1u << (last + 1))) != 0)
            {
                last++;
            }

            if (text.Length > 0)
            {
                text.Append(' ');
            }

            text.Append(line);
            if (last > line)
            {
                text.Append('-');
                text.Append(last);
            }

            line = last;
        }

        return text.ToString();
    }

    /// <summary>How many bits of a register are set.</summary>
    public static int Count(uint bits)
    {
        int count = 0;
        for (; bits != 0; bits &= bits - 1)
        {
            count++;
        }

        return count;
    }

    /// <summary>The place of the lowest bit set; the register is not 0.</summary>
    private static int Lowest(uint bits)
    {
        int place = 0;
        while ((bits & (1u << place)) == 0)
        {
            place++;
        }

        return place;
    }
}
