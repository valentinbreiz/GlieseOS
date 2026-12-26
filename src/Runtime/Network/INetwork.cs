using System;

namespace GlieseOS.Runtime.Network;

/// <summary>
/// The phone's network as the rest of the kernel reaches it: what an address gives, and how
/// the network is set. No app reaches it: the system downloads for an app what one of its
/// interfaces is about, and "system" tells an app how the network is set.
/// </summary>
internal interface INetwork
{
    /// <summary>
    /// Downloads what an http:// or https:// address answers a GET with. The phone waits for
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
}
