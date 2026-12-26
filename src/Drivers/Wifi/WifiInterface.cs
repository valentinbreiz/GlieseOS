using System;
using Cosmos.Kernel.HAL.Devices.Network;
using Cosmos.Kernel.HAL.DriverKit;
using Cosmos.Kernel.HAL.DriverKit.Threading;

namespace GlieseOS.Drivers.Wifi;

/// <summary>
/// The WiFi chip as the kernel's network stack knows it, once it is on a network: a card
/// that takes packets and hands over the ones that come.
/// <para>
/// The chip is spoken to by one thread only, the driver kit's worker, in
/// <see cref="Work"/>: a transfer to it is waited for, which cannot be done under the lock
/// the stack may call <see cref="Transmit"/> from. A packet to send is copied and left for
/// the worker, which is asked to come at once. It comes a hundred times a second besides,
/// since the chip's interrupt has no handler yet: a packet waits that long at most.
/// </para>
/// </summary>
internal sealed class WifiInterface : INetworkInterface
{
    /// <summary>How often the chip is asked for packets.</summary>
    public const uint PeriodMilliseconds = 10;

    /// <summary>The most passes one call of the worker makes: past it other drivers have their turn.</summary>
    private const int MostPasses = 16;

    /// <summary>The packets sent before what came is looked at again: what they are answered with goes to the same few frames.</summary>
    private const int MostSentAPass = 4;

    private readonly Bcm4381 _chip;
    private readonly BcmStation _station;
    private readonly IDriverLog _log;
    private readonly DeviceLock _lock;
    private readonly WorkItem _work;
    private readonly PacketTaker _taker;
    private readonly WifiOutgoing _outgoing = new();
    private readonly byte[] _room = new byte[WifiOutgoing.LongestPacket];
    private NetworkSink? _sink;
    private volatile bool _linkUp;

    private WifiInterface(DeviceBinding binding, Bcm4381 chip, BcmStation station, IDriverLog log)
    {
        _chip = chip;
        _station = station;
        _log = log;
        _lock = binding.CreateLock();
        _work = binding.CreateWorkItem(Work);
        _taker = Deliver;
        MacAddress = new MacAddress(chip.Address);
        _linkUp = station.IsOn;
    }

    /// <inheritdoc/>
    public string Name => "wifi";

    /// <inheritdoc/>
    public MacAddress MacAddress { get; }

    /// <inheritdoc/>
    public bool LinkUp => _linkUp;

    /// <summary>Gives a chip that is on a network to the kernel's stack. Thread context, from the driver's probe.</summary>
    /// <returns>Null once published, else why it is not: a kernel with no worker has nobody to serve the chip.</returns>
    public static string? Publish(DeviceBinding binding, Bcm4381 chip, BcmStation station, IDriverLog log)
    {
        WifiInterface network = new(binding, chip, station, log);
        network._sink = binding.PublishNetwork(network);
        if (binding.TrySchedulePeriodic(PeriodMilliseconds, network._work))
        {
            return null;
        }

        network._linkUp = false;
        network._sink.LinkChanged(false);
        return "this kernel has no worker to serve the card";
    }

    /// <summary>Leaves a packet for the worker to send. Any context: nothing here is waited for, and no memory is asked for.</summary>
    /// <returns>False when the watch is on no network, or when as many packets wait as can.</returns>
    public bool Transmit(ReadOnlySpan<byte> frame)
    {
        if (!_linkUp)
        {
            return false;
        }

        bool added;
        using (_lock.Acquire())
        {
            added = _outgoing.TryAdd(frame);
        }

        if (added)
        {
            _work.Schedule();
        }

        return added;
    }

    /// <summary>Takes what came and sends what waits, until there is neither. The worker's.</summary>
    private void Work()
    {
        if (!_linkUp)
        {
            return;
        }

        string? ended;
        try
        {
            ended = Exchange();
        }
        catch (Exception exception)
        {
            // The kit never runs again a work item that threw: the card says it is off instead.
            ended = exception.Message;
        }

        if (ended is null)
        {
            return;
        }

        // Before the link is said down: who sees it down then finds why.
        WifiStatus.Problem = ended;
        _linkUp = false;
        using (_lock.Acquire())
        {
            _outgoing.Clear();
        }

        _sink?.LinkChanged(false);
        _log.Stage($"net: off, {ended}");
    }

    private string? Exchange()
    {
        for (int pass = 0; pass < MostPasses; pass++)
        {
            int handed = _station.PacketsHanded;
            string? ended = _chip.Serve(_taker);
            if (ended is not null)
            {
                return ended;
            }

            int sent = SendWaiting();
            if (sent == 0 && _station.PacketsHanded == handed)
            {
                return null;
            }
        }

        return null;
    }

    /// <returns>How many packets were given to the chip.</returns>
    private int SendWaiting()
    {
        int sent = 0;
        while (sent < MostSentAPass && _station.CanSend)
        {
            int length;
            using (_lock.Acquire())
            {
                length = _outgoing.Take(_room);
            }

            if (length == 0)
            {
                break;
            }

            _station.Send(_room.AsSpan(0, length));
            sent++;
        }

        return sent;
    }

    private void Deliver(ReadOnlySpan<byte> packet)
    {
        _sink?.Receive(packet);
    }
}
