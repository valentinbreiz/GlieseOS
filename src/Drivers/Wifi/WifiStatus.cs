namespace GlieseOS.Drivers.Wifi;

/// <summary>
/// What the WiFi chip's drivers tell the rest of the kernel of the join: a network card says
/// that its link is up, not which network it is on, nor why it is on none.
/// </summary>
internal static class WifiStatus
{
    private static volatile string s_network = string.Empty;
    private static volatile string s_problem = string.Empty;

    /// <summary>The name of the network the watch joined or was told to join, as a panel can write it. Empty when it was told none.</summary>
    public static string Network
    {
        get => s_network;
        set => s_network = value;
    }

    /// <summary>Why the watch is not on it. Empty while it is, and before anything was tried.</summary>
    public static string Problem
    {
        get => s_problem;
        set => s_problem = value;
    }
}
