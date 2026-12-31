using System;
using System.Threading;

namespace GlieseOS.Drivers.Wifi;

/// <summary>
/// Between the kernel and the thread that alone speaks to the WiFi chip (<see cref="WifiCard"/>).
/// The kernel leaves what it asks here and goes on; the thread says here how the chip is. A
/// look or a join takes seconds, which no screen waits for.
/// <para>
/// One request waits at a time, the last one made: a network that is chosen takes the place of
/// the one chosen before it, and a look only of nothing.
/// </para>
/// </summary>
internal static class WifiRadio
{
    private static volatile WifiReport s_report = new();
    private static WifiRequest? s_request;
    private static volatile Action? s_wake;

    /// <summary>How the chip is now. It is another object each time something of it changed.</summary>
    public static WifiReport Report => s_report;

    /// <summary>What was asked of the chip and is not said of it yet, null for nothing. Read it before <see cref="Report"/>, which then has all that was asked before.</summary>
    public static WifiRequest? Waiting => Volatile.Read(ref s_request);

#if WIFI_BENCH
    private static volatile bool s_busy;

    /// <summary>Whether the thread did all it was asked, for the bench that then reads how it went.</summary>
    public static bool IsSettled => s_wake is null || (Waiting is null && !s_busy);

    /// <summary>The thread is at something, or done with it.</summary>
    public static void SetBusy(bool busy)
    {
        s_busy = busy;
    }

#endif
    /// <summary>Asks for a look at the networks around, unless something waits already.</summary>
    public static void Look()
    {
        if (Interlocked.CompareExchange(ref s_request, new WifiRequest(WifiRequestKind.Look), null) is null)
        {
            s_wake?.Invoke();
        }
    }

    /// <summary>Asks for a network to be joined: the one of these that is heard best.</summary>
    public static void Join(WifiKnownNetwork[] networks)
    {
        Ask(new WifiRequest(WifiRequestKind.Join, networks));
    }

    /// <summary>Asks for the network the chip is on to be left.</summary>
    public static void Leave()
    {
        Ask(new WifiRequest(WifiRequestKind.Leave));
    }

    /// <summary>The chip's thread starts: it is woken by this when something is asked.</summary>
    public static void Serve(Action wake)
    {
        s_wake = wake;
    }

    /// <summary>The chip is not to be asked anything any more: it does not work.</summary>
    public static void End()
    {
        s_wake = null;
        s_report = new WifiReport();
        Volatile.Write(ref s_request, null);
    }

    /// <summary>Says how the chip is, from its thread.</summary>
    public static void Say(WifiReport report)
    {
        s_report = report;
    }

    /// <summary>What was asked is said of the chip from now on: it waits no more, unless something else was asked since.</summary>
    public static void Taken(WifiRequest request)
    {
        Interlocked.CompareExchange(ref s_request, null, request);
    }

    private static void Ask(WifiRequest request)
    {
        Volatile.Write(ref s_request, request);
        s_wake?.Invoke();
    }
}
