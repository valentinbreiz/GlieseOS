using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using Cosmos.Kernel.System.Diagnostics;
using Cosmos.Kernel.System.Network;
using GlieseOS.Drivers.Wifi;
using GlieseOS.Settings;
using GlieseOS.Timekeeping;

namespace GlieseOS.Network;

/// <summary>
/// The device's place on its network: once a card is on one, it takes the address its user set
/// by hand, or asks for one with Cosmos's DHCP client, again and again until one is given.
/// <para>
/// All of it runs on a thread of its own, since the client waits for its answers, and the
/// watch goes on meanwhile. That thread alone changes how the card is set: a screen says what
/// it wants (<see cref="Use"/>), and shows what became of it (<see cref="Status"/>).
/// </para>
/// </summary>
internal static class NetworkLink
{
    /// <summary>How long the thread sleeps between two looks at the card, and after an address was asked for in vain.</summary>
    private const int LookMilliseconds = 500;
    private const int AskAgainMilliseconds = 3000;

    /// <summary>How long it waits before it asks for the time again, when no server gave it.</summary>
    private const int AskTimeAgainMilliseconds = 30000;

    /// <summary>The longest it sleeps at once: another setting is taken that soon.</summary>
    private const int NapMilliseconds = 100;

    private static volatile LinkStatus s_status = new();
    private static volatile AddressSettings s_wanted = AddressSettings.Default;
    private static volatile int s_asked;

    /// <summary>The setting the card is set as, and what the status last said was read from. The thread's own.</summary>
    private static AddressSettings s_taken = AddressSettings.Default;
    private static IPConfig? s_shown;

    /// <summary>The joins of the WiFi chip when the card last was given its address.</summary>
    private static int s_joins;

    /// <summary>Whether the time is to be asked for now, and when it last was, in Stopwatch ticks.</summary>
    private static volatile bool s_timeWanted = true;
    private static long s_timeAsked;

    /// <summary>How the device is on its network now. It is another object each time something of it changed.</summary>
    public static LinkStatus Status => s_status;

    /// <summary>How many times an address was asked for.</summary>
    public static int Asked => s_asked;

#if NETWORK_DIAGNOSTICS
    /// <summary>What <see cref="EchoMilliseconds"/> is when the answer did not come, and when none was asked for.</summary>
    public const int EchoLost = -1;
    public const int EchoNotAsked = -2;

    /// <summary>What the gateway's answer to one echo took, to the ten milliseconds.</summary>
    public static int EchoMilliseconds { get; private set; } = EchoNotAsked;
#endif

    /// <summary>Starts the thread, in a kernel with a network. Call it once the drivers have started.</summary>
    public static void Start()
    {
        if (!NetworkManager.IsEnabled)
        {
            return;
        }

        // Said once from here: a screen has the card as it is before the thread first runs.
        NetworkAdapter card = NetworkManager.Primary;
        Say(card, WithoutAddress(card));
        new Thread(Run).Start();
    }

    /// <summary>Has the device take its address as the setting says. Nothing is waited for: the thread does it, once it has the answer it may be waiting for.</summary>
    /// <param name="setting">The setting, which <see cref="AddressSettings.IsValidManual"/> accepted when it is set by hand.</param>
    public static void Use(AddressSettings setting)
    {
        s_wanted = setting;
    }

    /// <summary>Has the device ask a server for the time as soon as it is on its network, though one gave it already. Nothing is waited for.</summary>
    public static void WantTime()
    {
        s_timeWanted = true;
    }

    private static void Run()
    {
        while (true)
        {
            AddressSettings wanted = s_wanted;
            int pause;
            try
            {
                pause = Look(wanted);
            }
            catch (Exception exception)
            {
                Say(NetworkManager.Primary, LinkState.NoAddress);
                Write($"failed: {exception.Message}");
                pause = AskAgainMilliseconds;
            }

            for (int slept = 0; slept < pause && ReferenceEquals(wanted, s_wanted); slept += NapMilliseconds)
            {
                Thread.Sleep(NapMilliseconds);
            }
        }
    }

    /// <summary>Looks at the card once, and gives it the address it is to have when it is on a network without it.</summary>
    /// <returns>How long to wait before the next look.</returns>
    private static int Look(AddressSettings wanted)
    {
        NetworkAdapter card = NetworkManager.Primary;
        if (!card.IsValid || !card.LinkUp)
        {
            Say(card, WithoutAddress(card));
            return LookMilliseconds;
        }

        ForgetOther();
        bool taken = !ReferenceEquals(wanted, s_taken) && Take(card, wanted);
        s_taken = wanted;
        if (card.IPConfig is null)
        {
            if (!Ask(card))
            {
                Say(card, LinkState.NoAddress);
                return AskAgainMilliseconds;
            }

            taken = true;
        }

        Say(card, LinkState.On);
#if NETWORK_DIAGNOSTICS
        if (taken)
        {
            Echo(card.IPConfig);
        }
#endif
#if WIFI_BENCH
        if (taken)
        {
            Drivers.Bench.WifiBenchDriver.ReportNetwork();
        }
#endif
        AskTime();
        return LookMilliseconds;
    }

    /// <summary>
    /// Lets go of the address a server gave on the network the WiFi chip was on before this
    /// one: it is none here. An address set by hand stays, on any network.
    /// </summary>
    private static void ForgetOther()
    {
        int joins = WifiRadio.Report.Joins;
        if (joins == s_joins)
        {
            return;
        }

        s_joins = joins;
        if (s_taken.Automatic)
        {
            NetworkStack.RemoveAllConfigIP();
            ForgetNameservers();
        }
    }

    /// <summary>Asks the network for the time when it is wanted, then every so often until it is known, unless the device is told not to.</summary>
    private static void AskTime()
    {
        bool again = !SystemClock.IsFromNetwork && Stopwatch.GetElapsedTime(s_timeAsked).TotalMilliseconds >= AskTimeAgainMilliseconds;
        if (!SystemClock.IsAutomatic || !(s_timeWanted || again))
        {
            return;
        }

        s_timeWanted = false;
        if (NetworkTime.TryAsk(out DateTime utc, out string server))
        {
            SystemClock.TakeNetworkTime(utc, server);
        }

        s_timeAsked = Stopwatch.GetTimestamp();
    }

    /// <summary>Sets the card as another setting says: with the address set by hand, or without the one it had been.</summary>
    /// <returns>Whether the card has another address from here.</returns>
    private static bool Take(NetworkAdapter card, AddressSettings wanted)
    {
        if (wanted.Automatic)
        {
            // An address a server gave stays: only one set by hand is let go.
            if (!s_taken.Automatic)
            {
                NetworkStack.RemoveAllConfigIP();
                ForgetNameservers();
                Write("the address set by hand is let go");
            }

            return false;
        }

        IPConfig.Enable(card, ToAddress(wanted.Address), ToAddress(wanted.SubnetMask), ToAddress(wanted.Gateway));
        ForgetNameservers();
        if (wanted.DnsServer.Length != 0)
        {
            DnsConfig.Add(ToAddress(wanted.DnsServer));
        }

        Write($"address {wanted.Address} mask {wanted.SubnetMask} gateway {OrNone(wanted.Gateway)}, set by hand");
        return true;
    }

    /// <summary>Asks a DHCP server for an address.</summary>
    /// <returns>Whether one was given.</returns>
    private static bool Ask(NetworkAdapter card)
    {
        s_asked++;
        Say(card, LinkState.Asking);
        int waited;
        using (DhcpClient client = new(card))
        {
            waited = client.SendDiscoverPacket();
        }

        IPConfig? given = card.IPConfig;
        if (waited < 0 || given is null)
        {
            Write($"no address, try {s_asked}");
            return false;
        }

        Write($"address {given.Address} mask {given.SubnetMask} gateway {given.DefaultGateway}, try {s_asked}");
        return true;
    }

    /// <summary>How far a card with no address got.</summary>
    private static LinkState WithoutAddress(NetworkAdapter card)
    {
        if (!card.IsValid)
        {
            return LinkState.NoCard;
        }

        return card.LinkUp ? LinkState.Asking : LinkState.Off;
    }

    /// <summary>Has <see cref="Status"/> say how the card is, when it does not already.</summary>
    private static void Say(NetworkAdapter card, LinkState state)
    {
        IPConfig? config = state == LinkState.On ? card.IPConfig : null;
        LinkStatus said = s_status;
        string network = WifiStatus.Network;
        if (network.Length == 0)
        {
            network = card.Name ?? string.Empty;
        }

        string problem = WifiStatus.Problem;
        if (said.State == state && ReferenceEquals(config, s_shown) && ReferenceEquals(said.Setting, s_taken) && said.Network == network && said.Problem == problem)
        {
            return;
        }

        s_shown = config;
        IReadOnlyList<Address> servers = DnsConfig.Nameservers;
        s_status = new LinkStatus
        {
            State = state,
            Network = network,
            Problem = problem,
            MacAddress = card.MacAddress?.ToString() ?? string.Empty,
            Address = Text(config?.Address),
            SubnetMask = Text(config?.SubnetMask),
            Gateway = Text(config?.DefaultGateway),
            DnsServer = Text(config is null || servers.Count == 0 ? null : servers[0]),
            Setting = s_taken,
        };
    }

    /// <summary>Forgets every DNS server: the ones a server's lease gave, or the one set by hand.</summary>
    private static void ForgetNameservers()
    {
        while (DnsConfig.Nameservers.Count != 0)
        {
            DnsConfig.Remove(DnsConfig.Nameservers[0]);
        }
    }

    /// <summary>An address the setting holds, 0.0.0.0 for one it leaves empty.</summary>
    private static Address4 ToAddress(string text)
    {
        return AddressSettings.TryParse(text, out uint value) ? new Address4(value) : Address4.Zero;
    }

    /// <summary>An address as it is written, empty for none: a lease that names no gateway leaves it at 0.0.0.0.</summary>
    private static string Text(Address? address)
    {
        return address is null || address.IsZero ? string.Empty : address.ToString() ?? string.Empty;
    }

    private static string OrNone(string text)
    {
        return text.Length == 0 ? "none" : text;
    }

#if NETWORK_DIAGNOSTICS
    /// <summary>Asks the gateway for one echo: an address says the broadcasts go through, an echo that what is sent to one does, both ways.</summary>
    private static void Echo(IPConfig? config)
    {
        EchoMilliseconds = EchoNotAsked;
        if (config is null || config.DefaultGateway.IsZero)
        {
            return;
        }

        using IcmpClient client = new();
        client.Connect(config.DefaultGateway);
        client.SendEcho();
        EndPoint source = new(Address4.Zero, 0);
        EchoMilliseconds = client.Receive(ref source);
        Write(EchoMilliseconds < 0 ? "no echo from the gateway" : $"echo from {source.Address}");
    }
#endif

    private static void Write(string text)
    {
        Log.WriteString("[GlieseOS] network: ");
        Log.WriteString(text);
        Log.WriteString("\n");
    }
}
