// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;
using GlieseOS.Settings;

namespace GlieseOS.Network;

/// <summary>
/// The device's network as the rest of the kernel reaches it: what an address gives, and how
/// the network is set. No app reaches it: the system downloads for an app what one of its
/// interfaces is about, and "system" tells an app how the network is set.
/// </summary>
internal interface INetwork
{
    /// <summary>
    /// Downloads what an http:// or https:// address answers a GET with. The device waits for
    /// it. A redirect is not followed.
    /// </summary>
    /// <param name="url">The address.</param>
    /// <param name="maxBytes">The most bytes the caller takes: a larger answer is not kept.</param>
    /// <param name="progress">
    /// Called as the answer comes, with the bytes received so far, then the bytes the server
    /// said it sends, 0 when it did not say. Null when nothing shows it.
    /// </param>
    /// <param name="body">Takes what was downloaded. Empty unless the answer is <see cref="DownloadResult.Done"/>.</param>
    DownloadResult Download(string url, int maxBytes, Action<int, int>? progress, out byte[] body);

    /// <summary>
    /// How the network is set now. The first time, when nothing was downloaded before, the
    /// phone asks a DHCP server for its address and waits for the answer. After that it tells
    /// what it has, and only a download asks again.
    /// </summary>
    NetworkConfiguration ReadConfiguration();

    /// <summary>
    /// Has the device take its address as the setting says, at once: an address set by hand is
    /// in force when this returns, and one from a DHCP server is asked for the next time
    /// something needs the network.
    /// </summary>
    /// <param name="address">The setting, which <see cref="AddressSettings.IsValidManual"/> accepted when it is set by hand.</param>
    void UseAddress(AddressSettings address);

    /// <summary>How the device is on its network now. Nothing is waited for.</summary>
    LinkStatus ReadLink();
}
