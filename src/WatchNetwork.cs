using System;
using System.Threading;
using Cosmos.Kernel.System.Diagnostics;
using Cosmos.Kernel.System.Network;

namespace GlieseOS;

/// <summary>
/// The watch's place on its network: once a card is on one, an address is asked for with
/// Cosmos's DHCP client, again and again until one is given. It runs on a thread of its own,
/// since the client waits for its answers, and the watch goes on meanwhile.
/// </summary>
internal static class WatchNetwork
{
    /// <summary>How long the thread sleeps between two looks at the card, and after an address was asked for in vain.</summary>
    private const int LookMilliseconds = 500;
    private const int AskAgainMilliseconds = 3000;

    private static volatile WatchNetworkState s_state;
    private static volatile string s_address = string.Empty;
    private static volatile string s_gateway = string.Empty;
    private static volatile int s_asked;

    /// <summary>How far the watch got. The other properties are of the state it says.</summary>
    public static WatchNetworkState State => s_state;

    /// <summary>The address the watch was given, and the one of what leads out of its network; empty before.</summary>
    public static string Address => s_address;

    public static string Gateway => s_gateway;

    /// <summary>How many times an address was asked for.</summary>
    public static int Asked => s_asked;

#if WIFI_DIAGNOSTICS
    /// <summary>What the gateway's answer to one echo took, to the ten milliseconds; -1 when it did not come, -2 when none was asked for.</summary>
    public static int EchoMilliseconds { get; private set; } = -2;
#endif

    /// <summary>Starts the thread, in a kernel with a network. Call it once the drivers have started.</summary>
    public static void Start()
    {
        if (!NetworkManager.IsEnabled)
        {
            return;
        }

        new Thread(Run).Start();
    }

    private static void Run()
    {
        while (true)
        {
            int pause = LookMilliseconds;
            try
            {
                pause = Look();
            }
            catch (Exception exception)
            {
                s_state = WatchNetworkState.NoAddress;
                Write($"failed: {exception.Message}");
                pause = AskAgainMilliseconds;
            }

            Thread.Sleep(pause);
        }
    }

    /// <summary>Looks at the card once, and asks for an address when it is on a network without one.</summary>
    /// <returns>How long to wait before the next look.</returns>
    private static int Look()
    {
        NetworkAdapter card = NetworkManager.Primary;
        if (!card.IsValid)
        {
            s_state = WatchNetworkState.NoCard;
            return LookMilliseconds;
        }

        if (!card.LinkUp)
        {
            s_state = WatchNetworkState.Off;
            return LookMilliseconds;
        }

        if (card.IPConfig is not null)
        {
            s_state = WatchNetworkState.On;
            return LookMilliseconds;
        }

        s_state = WatchNetworkState.Asking;
        s_asked++;
        int waited;
        using (DhcpClient client = new(card))
        {
            waited = client.SendDiscoverPacket();
        }

        IPConfig? given = card.IPConfig;
        if (waited < 0 || given is null)
        {
            s_state = WatchNetworkState.NoAddress;
            Write($"no address, try {s_asked}");
            return AskAgainMilliseconds;
        }

        s_address = given.Address.ToString() ?? string.Empty;
        s_gateway = given.DefaultGateway.ToString() ?? string.Empty;
        s_state = WatchNetworkState.On;
        Write($"address {s_address} mask {given.SubnetMask} gateway {s_gateway}, try {s_asked}");
#if WIFI_DIAGNOSTICS
        Echo(given.DefaultGateway);
#endif
#if WIFI_BENCH
        Drivers.Bench.WifiBenchDriver.ReportNetwork();
#endif
        return LookMilliseconds;
    }

#if WIFI_DIAGNOSTICS
    /// <summary>Asks the gateway for one echo: an address says the broadcasts go through, an echo that what is sent to one does, both ways.</summary>
    private static void Echo(Address gateway)
    {
        using IcmpClient client = new();
        client.Connect(gateway);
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
