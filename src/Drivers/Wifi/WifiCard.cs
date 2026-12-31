using System;
using System.Collections.Generic;
using Cosmos.Kernel.HAL.Devices.Network;
using Cosmos.Kernel.HAL.DriverKit;
using Cosmos.Kernel.HAL.DriverKit.Threading;

namespace GlieseOS.Drivers.Wifi;

/// <summary>
/// The WiFi chip as the kernel's network stack knows it: a card that takes packets and hands
/// over the ones that come, whose link is up while the chip is on a network.
/// <para>
/// The chip is spoken to by one thread only, the card's own, in <see cref="Run"/>: a transfer
/// to it is waited for, which cannot be done under the lock the stack may call
/// <see cref="Transmit"/> from, and a look at the networks around or a join takes seconds,
/// which the driver kit's worker, whose turn the touchscreen waits for too, has not. A packet
/// to send is copied and left for the thread, which is woken at once. It looks at the chip a
/// hundred times a second besides, since the chip's interrupt has no handler yet: a packet
/// waits that long at most.
/// </para>
/// <para>
/// What the kernel asks of the chip, a look, a join, to leave a network, comes through
/// <see cref="WifiRadio"/>, and what becomes of it is said there.
/// </para>
/// </summary>
internal sealed class WifiCard : INetworkInterface
{
    /// <summary>How often the chip is asked for packets while it is on a network, and what is asked is looked for while it is on none.</summary>
    private const uint PeriodMilliseconds = 10;
    private const uint RestMilliseconds = 1000;

    /// <summary>The most passes over the network before what is asked of the chip is looked at again.</summary>
    private const int MostPasses = 16;

    /// <summary>The packets sent before what came is looked at again: what they are answered with goes to the same few frames.</summary>
    private const int MostSentAPass = 4;

    private readonly DeviceBinding _binding;
    private readonly Bcm4381 _chip;
    private readonly BcmStation _station;
    private readonly KitHost _host;
    private readonly DeviceLock _lock;
    private readonly DeviceEvent _wake;
    private readonly PacketTaker _taker;
    private readonly WifiOutgoing _outgoing = new();
    private readonly byte[] _room = new byte[WifiOutgoing.LongestPacket];
    private NetworkSink? _sink;
    private volatile bool _linkUp;

    // What the card says of the chip. The thread's own.
    private WifiRadioState _state = WifiRadioState.Off;
    private WifiKnownNetwork? _network;
    private WifiProblem _problem;
    private bool _looking;
    private int _looks;
    private int _joins;

    private WifiCard(DeviceBinding binding, Bcm4381 chip, BcmStation station, KitHost host)
    {
        _binding = binding;
        _chip = chip;
        _station = station;
        _host = host;
        _lock = binding.CreateLock();
        _wake = binding.CreateEvent();
        _taker = Deliver;
        MacAddress = new MacAddress(chip.Address);
    }

    /// <inheritdoc/>
    public string Name => "wifi";

    /// <inheritdoc/>
    public MacAddress MacAddress { get; }

    /// <inheritdoc/>
    public bool LinkUp => _linkUp;

    /// <summary>Gives a chip whose firmware runs to the kernel's stack, and starts its thread. Thread context, from the driver's probe.</summary>
    /// <returns>Null once published, else why it is not: a kernel with no scheduler has no thread to serve the chip.</returns>
    public static string? Publish(DeviceBinding binding, Bcm4381 chip, BcmStation station, KitHost host)
    {
        WifiCard card = new(binding, chip, station, host);
        card._sink = binding.PublishNetwork(card);
        card.Say();
        WifiRadio.Serve(card._wake.Signal);
#if WIFI_BENCH
        WifiRadio.SetBusy(true);
#endif
        if (binding.TryStartThread("wifi", card.Run, out _))
        {
            return null;
        }

        WifiRadio.End();
        return "this kernel has no thread to serve the card";
    }

    /// <summary>Leaves a packet for the thread to send. Any context: nothing here is waited for, and no memory is asked for.</summary>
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
            _wake.Signal();
        }

        return added;
    }

    /// <summary>The thread: brings the radio up and looks once around, then serves the network the chip is on and does what is asked of it.</summary>
    private void Run()
    {
        _host.Sleeps = true;
        if (!Start())
        {
            return;
        }

        while (!_binding.IsDetaching)
        {
            WifiRequest? request = WifiRadio.Waiting;
#if WIFI_BENCH
            WifiRadio.SetBusy(request is not null);
#endif
            if (request is not null)
            {
                Do(request);
                continue;
            }

            if (_linkUp)
            {
                Serve();
            }

            _binding.Wait(_wake, _linkUp ? PeriodMilliseconds : RestMilliseconds);
        }
    }

    /// <returns>False when the radio did not come up: there is then nothing to serve.</returns>
    private bool Start()
    {
        _looking = true;
        Say();
        string? failure = Guarded(_chip.LookForNetworks);
        _looking = false;
        if (!_station.IsUp)
        {
            WifiStatus.Problem = failure ?? "the radio did not come up";
            _host.Stage($"wl: {WifiStatus.Problem}");
            WifiRadio.End();
            return false;
        }

        // A look that failed says nothing of the next one.
        EndLook(failure);
        return true;
    }

    /// <summary>Does what is asked. What the chip is at is said first, so that nobody takes what it was for the answer.</summary>
    private void Do(WifiRequest request)
    {
        switch (request.Kind)
        {
            case WifiRequestKind.Look:
                _looking = true;
                Say();
                WifiRadio.Taken(request);
                Look();
                break;
            case WifiRequestKind.Join:
                SayJoining(request.Networks[0]);
                WifiRadio.Taken(request);
                Leave();
                Join(request.Networks);
                break;
            case WifiRequestKind.Leave:
                _state = WifiRadioState.Off;
                _problem = WifiProblem.None;
                _network = null;
                WifiStatus.Network = string.Empty;
                WifiStatus.Problem = "no network is chosen";
                Say();
                WifiRadio.Taken(request);
                Leave();
                break;
        }
    }

    /// <summary>Looks for the networks around. The network the chip is on goes on meanwhile.</summary>
    private void Look()
    {
        _looking = true;
        Say();
        bool on = _linkUp;
        string? failure = Guarded(() => _chip.LookAgain(on ? _taker : null, on ? SendWaiting : null));
        _looking = false;
        EndLook(failure);
    }

    private void EndLook(string? failure)
    {
        if (failure is not null)
        {
            _host.Stage($"scan: {failure}");
        }

        _looks++;
        Say();
    }

    /// <summary>Joins the one of these networks that is heard best, and the next when it does not take the station.</summary>
    private void Join(WifiKnownNetwork[] networks)
    {
        // One that was not heard the last time may be there by now.
        List<WifiKnownNetwork> heard = Heard(networks);
        if (heard.Count == 0)
        {
            Look();
            heard = Heard(networks);
        }

        string? failure = "the network to join was not heard";
        _problem = WifiProblem.NotHeard;
        for (int i = 0; i < heard.Count && failure is not null; i++)
        {
            WifiKnownNetwork network = heard[i];
            SayJoining(network);
            failure = Guarded(() => _chip.Join(network));
            _problem = failure is null ? WifiProblem.None
                : _station.PassphraseRefused ? WifiProblem.Passphrase
                : _station.JoinStep == WifiJoinStep.NotHeard ? WifiProblem.NotHeard
                : WifiProblem.Refused;
        }

        if (failure is not null)
        {
            _state = WifiRadioState.Off;
            WifiStatus.Problem = failure;
            _host.Stage($"join: {failure}");
            Say();
            return;
        }

        // What the network is comes before its link: who sees the link up then finds the rest.
        _state = WifiRadioState.On;
        _joins++;
        WifiStatus.Problem = string.Empty;
        Say();
        _host.Stage("net: the kernel's card");
        SetLink(true);
    }

    private void SayJoining(WifiKnownNetwork network)
    {
        _state = WifiRadioState.Joining;
        _network = network;
        _problem = WifiProblem.None;
        WifiStatus.Network = WifiNetwork.Readable(network.Name);
        WifiStatus.Problem = "the network is being joined";
        Say();
    }

    /// <summary>These networks as the last look heard them, the strongest first.</summary>
    private List<WifiKnownNetwork> Heard(WifiKnownNetwork[] networks)
    {
        List<WifiKnownNetwork> heard = [];
        List<WifiNetwork> around = _station.Networks;
        for (int i = 0; i < around.Count; i++)
        {
            for (int j = 0; j < networks.Length; j++)
            {
                if (around[i].NameBytes.AsSpan().SequenceEqual(networks[j].Name) && !heard.Contains(networks[j]))
                {
                    heard.Add(networks[j]);
                }
            }
        }

        return heard;
    }

    /// <summary>Has the chip on no network. The stack is told first: it sends nothing more.</summary>
    private void Leave()
    {
        SetLink(false);
        Guarded(() =>
        {
            _chip.Leave();
            return null;
        });
    }

    /// <summary>Takes what came and sends what waits, until there is neither.</summary>
    private void Serve()
    {
        string? ended = Guarded(Exchange);
        if (ended is null)
        {
            return;
        }

        // Before the link is said down: who sees it down then finds why.
        WifiStatus.Problem = ended;
        _state = WifiRadioState.Off;
        _problem = WifiProblem.Refused;
        Say();
        SetLink(false);
        _host.Stage($"net: off, {ended}");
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

            int sent = _station.PacketsSent;
            SendWaiting();
            if (_station.PacketsSent == sent && _station.PacketsHanded == handed)
            {
                return null;
            }
        }

        return null;
    }

    /// <summary>Gives the chip a few of the packets that wait, as far as it takes them.</summary>
    private void SendWaiting()
    {
        for (int sent = 0; sent < MostSentAPass && _station.CanSend; sent++)
        {
            int length;
            using (_lock.Acquire())
            {
                length = _outgoing.Take(_room);
            }

            if (length == 0)
            {
                return;
            }

            _station.Send(_room.AsSpan(0, length));
        }
    }

    private void SetLink(bool up)
    {
        if (up == _linkUp)
        {
            return;
        }

        _linkUp = up;
        if (!up)
        {
            using (_lock.Acquire())
            {
                _outgoing.Clear();
            }
        }

        _sink?.LinkChanged(up);
    }

    /// <summary>Does something with the chip. An exception ends that thing, not the thread: nobody else would serve the chip.</summary>
    private static string? Guarded(Func<string?> action)
    {
        try
        {
            return action();
        }
        catch (Exception exception)
        {
            return exception.Message;
        }
    }

    private void Say()
    {
        WifiRadio.Say(new WifiReport
        {
            State = _state,
            Network = _network,
            AccessPoint = _state == WifiRadioState.On ? _station.JoinTarget : null,
            Problem = _problem,
            IsLooking = _looking,
            Looks = _looks,
            Heard = _looking ? WifiRadio.Report.Heard : [.. _station.Networks],
            Joins = _joins,
        });
    }

    private void Deliver(ReadOnlySpan<byte> packet)
    {
        _sink?.Receive(packet);
    }
}
