using System;
using System.Collections.Generic;
using System.Text;
using GlieseOS.Drivers.Sdio;

namespace GlieseOS.Drivers.Wifi;

/// <summary>
/// The chip as a station: what its firmware is asked once it runs, so that it looks for
/// networks. The firmware is told which of its events the host wants, its radio is brought
/// up, and a scan is ordered; the networks come back one an event.
/// <para>
/// Nothing waits for an interrupt: the chip is asked for frames until the scan is over or
/// its time is up. The firmware's events come as packets among the network's own; the ones
/// that are no event are counted and dropped, since no network is joined.
/// </para>
/// </summary>
internal sealed class BcmStation
{
    /// <summary>The command that brings the firmware's radio up.</summary>
    private const uint BringUp = 2;

    /// <summary>What the firmware says of a variable or a command it does not have.</summary>
    private const int NotSupported = -23;

    /// <summary>
    /// The firmware's mask of the events it sends: four bytes (a version, what to do with
    /// the mask, its length, and how much of it a host reads), then a bit an event.
    /// </summary>
    private const string MaskVariable = "event_msgs_ext";
    private const int MaskHeaderLength = 4;
    private const int MaskLength = (BcmEvent.EventCount + 7) / 8;
    private const byte MaskVersion = 1;
    private const byte ReplaceMask = 3;
    private const int MaskCommandAt = 1;
    private const int MaskLengthAt = 2;
    private const int MaskAnswerLength = 256;

    /// <summary>What the firmware says it can do, words with spaces between, and the length of the buffer it is asked in.</summary>
    private const string CapabilitiesVariable = "cap";
    private const int CapabilitiesLength = 1024;

    /// <summary>The country the firmware keeps to: its name twice, four bytes each, with a revision between.</summary>
    private const string CountryVariable = "country";
    private const int CountryLength = 12;
    private const int CountryCodeAt = 8;
    private const int CountryRevisionAt = 4;

    /// <summary>The answer to the version of scans: a version, a length, then the version asked for.</summary>
    private const int ScanVersionLength = 6;
    private const int ScanVersionAt = 4;
    private const int ShortAnswerLength = 64;

    /// <summary>How long a scan is given, and how often the chip is asked for frames.</summary>
    private const uint ScanWaitMicroseconds = 12000000;
    private const uint ScanStepMicroseconds = 2000;

    private readonly BcmFrames _frames;
    private readonly BcmControl _control;
    private readonly IDelay _delay;
    private readonly IDriverLog _log;

    private ushort _scanNumber;

    public BcmStation(BcmFrames frames, BcmControl control, IDelay delay, IDriverLog log)
    {
        _frames = frames;
        _control = control;
        _delay = delay;
        _log = log;
    }

    /// <summary>Whether the firmware's radio was brought up.</summary>
    public bool IsUp { get; private set; }

    /// <summary>The layout of a scan's order the firmware takes: 2 or 3, or <see cref="BcmScan.FirstLayout"/>.</summary>
    public int ScanVersion { get; private set; }

    /// <summary>What the firmware says it can do, as it says it; empty when it did not.</summary>
    public string Capabilities { get; private set; } = string.Empty;

    /// <summary>The country the firmware keeps to and its revision there; empty when it did not say.</summary>
    public string Country { get; private set; } = string.Empty;

    /// <summary>The networks the last scan found, the strongest first.</summary>
    public List<WifiNetwork> Networks { get; } = [];

    /// <summary>Whether a scan was run to its end, and how it ended when it did not.</summary>
    public bool Scanned { get; private set; }

    public string? ScanFailure { get; private set; }

    /// <summary>How long the last scan waited, not counting the time the bus took.</summary>
    public uint ScanMilliseconds { get; private set; }

    /// <summary>The events read, the ones among them of a scan, the packets with an event's type that did not check, and the packets that were no event.</summary>
    public int Events { get; private set; }

    public int ScanEvents { get; private set; }

    public int BadEvents { get; private set; }

    public int OtherPackets { get; private set; }

    /// <summary>What the last event or result that did not check failed on; empty when all did.</summary>
    public string LastBad { get; private set; } = string.Empty;

    /// <summary>Whether the firmware names a capability, a whole word of what it says it can do.</summary>
    public bool Can(string capability)
    {
        return $" {Capabilities} ".Contains($" {capability} ", StringComparison.Ordinal);
    }

    /// <summary>Tells the firmware which events to send, brings its radio up and asks what it takes and can do.</summary>
    /// <returns>Null once the radio is up, else the step that did not pass.</returns>
    public string? Start()
    {
        // The mask is read and written back with the events this driver reads added, as the
        // watch's own kernel does: what the firmware sends of itself stays.
        _log.Stage("wl: events");
        byte[] mask = new byte[MaskAnswerLength];
        byte[] asked = new byte[MaskHeaderLength + MaskLength];
        asked[0] = MaskVersion;
        asked[MaskLengthAt] = MaskLength;
        string? failure = _control.Get(MaskVariable, asked, mask);
        if (failure is not null)
        {
            return failure;
        }

        // A mask of another version or length is said and taken as it came, as the watch's
        // own kernel takes it.
        if (mask[0] != MaskVersion || mask[MaskLengthAt] != MaskLength)
        {
            _log.Stage($"wl: events' mask reads {mask[0]:X} {mask[MaskLengthAt]:X}");
        }

        mask.AsSpan(MaskHeaderLength, MaskLength).CopyTo(asked.AsSpan(MaskHeaderLength));
        asked[MaskCommandAt] = ReplaceMask;
        asked[MaskLengthAt] = MaskLength;
        asked[MaskHeaderLength + ((int)BcmEvent.ScanResult / 8)] |= (byte)(1 << ((int)BcmEvent.ScanResult % 8));
        failure = _control.Set(MaskVariable, asked);
        if (failure is not null)
        {
            return failure;
        }

        _log.Stage("wl: up");
        failure = _control.Order(BringUp, "up", [0, 0, 0, 0]);
        if (failure is not null)
        {
            return failure;
        }

        IsUp = true;

        // A firmware that does not know the question takes the first layout. Another
        // refusal is said, and the first layout tried, as the watch's own kernel goes on.
        byte[] answer = new byte[ShortAnswerLength];
        failure = _control.Get(BcmScan.VersionVariable, answer);
        if (failure is null)
        {
            int version = answer[ScanVersionAt] | (answer[ScanVersionAt + 1] << 8);
            if (version != BcmScan.SecondVersion && version != BcmScan.ThirdVersion)
            {
                return $"scans of version {version} are not known";
            }

            ScanVersion = version;
        }
        else if (_control.LastRefusal != NotSupported)
        {
            _log.Stage($"wl: {failure}");
        }

        // Neither of the next two stops anything: what the firmware can do and the country
        // it keeps to are read to be said.
        byte[] capabilities = new byte[CapabilitiesLength];
        failure = _control.Get(CapabilitiesVariable, capabilities);
        if (failure is null)
        {
            Capabilities = Text(capabilities, capabilities.Length);
        }
        else
        {
            _log.Stage($"wl: {failure}");
        }

        Array.Clear(answer);
        failure = _control.Get(CountryVariable, answer);
        if (failure is null)
        {
            int revision = answer[CountryRevisionAt] | (answer[CountryRevisionAt + 1] << 8) | (answer[CountryRevisionAt + 2] << 16) | (answer[CountryRevisionAt + 3] << 24);
            Country = $"{Text(answer.AsSpan(CountryCodeAt), CountryLength - CountryCodeAt)}/{revision}";
        }
        else
        {
            _log.Stage($"wl: {failure}");
        }

        _log.Stage($"wl: scans v{ScanVersion}, country {Country}, {Capabilities.Length} of caps");
        return null;
    }

    /// <summary>Orders a scan of every channel and reads the networks until the firmware says it is over.</summary>
    /// <returns>Null once the scan ended by itself, else what stopped it. The networks found until then are kept either way.</returns>
    public string? Scan()
    {
        Networks.Clear();
        Scanned = false;
        ScanMilliseconds = 0;
        ushort number = _scanNumber;
        _log.Stage($"scan: asking, layout {ScanVersion}");
        string? failure = _control.Set(BcmScan.Variable, BcmScan.Order(ScanVersion, number));
        if (failure is not null)
        {
            ScanFailure = failure;
            return failure;
        }

        uint waited = 0;
        bool over = false;
        while (!over && failure is null && waited < ScanWaitMicroseconds)
        {
            SdioStatus status = _frames.Poll();
            if (status != SdioStatus.Done)
            {
                failure = $"the chip's frames failed ({status})";
                break;
            }

            for (byte[]? packet = _frames.TakePacket(); packet is not null && !over; packet = _frames.TakePacket())
            {
                over = Take(packet, number, ref failure);
            }

            if (!over)
            {
                _delay.Wait(ScanStepMicroseconds);
                waited += ScanStepMicroseconds;
            }
        }

        // The next scan has another number, so that a late result of this one is not taken for its own.
        _scanNumber++;
        ScanMilliseconds = waited / 1000;
        if (failure is null && !over)
        {
            failure = _frames.FirmwareHasStopped ? "the firmware stopped during the scan" : $"the scan was not over after {ScanMilliseconds} ms";
        }

        SortBySignal();
        Scanned = failure is null;
        ScanFailure = failure;
        _log.Stage($"scan: {Networks.Count} networks, {ScanMilliseconds} ms, {ScanEvents} results");
        if (BadEvents != 0)
        {
            _log.Stage($"scan: {BadEvents} did not check ({LastBad})");
        }

        return failure;
    }

    /// <summary>Takes one packet from the firmware during a scan.</summary>
    /// <returns>Whether the scan is over.</returns>
    private bool Take(byte[] packet, ushort number, ref string? failure)
    {
        BcmEvent? read = BcmEvent.Read(packet, out bool isEvent, out string why);
        if (read is null)
        {
            if (why.Length != 0)
            {
                BadEvents++;
                LastBad = why;
            }
            else if (!isEvent)
            {
                OtherPackets++;
            }

            return false;
        }

        Events++;
        if (read.Number != BcmEvent.ScanResult)
        {
            return false;
        }

        ScanEvents++;
        if (read.Status == BcmEvent.Partial)
        {
            WifiNetwork? network = BcmScan.Network(read.Data, number, out why);
            if (network is not null)
            {
                Keep(network);
            }
            else if (why.Length != 0)
            {
                BadEvents++;
                LastBad = why;
            }

            return false;
        }

        if (read.Status != BcmEvent.Success)
        {
            failure = read.Status == BcmEvent.Aborted ? "the firmware gave the scan up" : $"the scan ended with {read.Status}";
        }

        return true;
    }

    /// <summary>Keeps a network once: an access point heard twice in a scan stays as it was heard best.</summary>
    private void Keep(WifiNetwork network)
    {
        for (int i = 0; i < Networks.Count; i++)
        {
            if (Networks[i].IsSameAs(network))
            {
                if (network.Signal > Networks[i].Signal)
                {
                    Networks[i] = network;
                }

                return;
            }
        }

        Networks.Add(network);
    }

    /// <summary>Puts the networks in order, the strongest first; two as strong stay in the order they were heard.</summary>
    private void SortBySignal()
    {
        for (int i = 1; i < Networks.Count; i++)
        {
            WifiNetwork network = Networks[i];
            int at = i;
            for (; at > 0 && Networks[at - 1].Signal < network.Signal; at--)
            {
                Networks[at] = Networks[at - 1];
            }

            Networks[at] = network;
        }
    }

    /// <summary>The text a buffer starts with, up to its first zero or <paramref name="most"/> bytes, without what a panel cannot show.</summary>
    private static string Text(ReadOnlySpan<byte> bytes, int most)
    {
        StringBuilder text = new();
        for (int i = 0; i < bytes.Length && i < most && bytes[i] != 0; i++)
        {
            char c = (char)bytes[i];
            text.Append(c >= ' ' && c < 0x7F ? c : ' ');
        }

        return text.ToString().Trim();
    }
}
