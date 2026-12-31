// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;

namespace GlieseOS.Sdk;

/// <summary>
/// The WiFi networks around the device, and the one it is on: the "wifi" interface. An app has
/// it when its package.xml asks, with &lt;Uses interface="wifi" /&gt;; without it, the app is
/// not loaded.
/// <para>
/// The device goes about what is asked here on its own time, and keeps at it with the app
/// closed: a method returns at once, and <see cref="Status" /> says what came of it. It knows
/// the networks it joined, and joins the one of them it hears best when it starts; one with no
/// storage knows them until it restarts.
/// </para>
/// </summary>
public static class Wifi
{
    /// <summary>The lengths a password can have.</summary>
    public const int ShortestPassword = 8;
    public const int LongestPassword = 63;

    /// <summary>How the device's WiFi is now.</summary>
    public static WifiStatus Status => WifiImports.Status();

    /// <summary>The networks heard the last time the device looked: the one it is on first, then the ones it knows, then the others.</summary>
    public static WifiNetwork[] Networks()
    {
        return WifiImports.Networks();
    }

    /// <summary>Has the device look around again, which takes some seconds. <see cref="Status" /> counts the looks.</summary>
    public static void Look()
    {
        WifiImports.Look();
    }

    /// <summary>Has the device join a network, in the place of the one it is on. One it joined is known from then on.</summary>
    /// <param name="network">The network's id, from <see cref="Networks" />.</param>
    /// <param name="password">Its password, empty for an open network and for one the device knows.</param>
    /// <returns>False, with nothing done, when the text can be no password, or when the network needs one that is not known.</returns>
    public static bool Join(uint network, string password = "")
    {
        ArgumentNullException.ThrowIfNull(password);
        return WifiImports.Join(network, password);
    }

    /// <summary>Has the device leave its network. It is on none until one is joined, or until it restarts.</summary>
    public static void Leave()
    {
        WifiImports.Leave();
    }

    /// <summary>Forgets a network and its password. The device leaves it when it is on it.</summary>
    public static void Forget(uint network)
    {
        WifiImports.Forget(network);
    }
}
