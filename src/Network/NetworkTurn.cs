using System.Threading;

namespace GlieseOS.Network;

/// <summary>
/// Whose turn it is to ask the network's name server: Cosmos's DNS client always answers on
/// the same port, so two threads that ask at once would take each other's answer. The clock
/// asks on the network's thread, a download on the kernel's.
/// </summary>
internal static class NetworkTurn
{
    private const int NapMilliseconds = 10;

    private static int s_taken;

    /// <summary>Waits for the turn, and takes it. <see cref="Give"/> it back.</summary>
    public static void Take()
    {
        while (Interlocked.CompareExchange(ref s_taken, 1, 0) != 0)
        {
            Thread.Sleep(NapMilliseconds);
        }
    }

    public static void Give()
    {
        Volatile.Write(ref s_taken, 0);
    }
}
