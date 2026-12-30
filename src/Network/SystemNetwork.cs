using System;
using System.Security.Authentication;
using System.Threading;
using Cosmos.Network.Http;
using GlieseOS.Apps;
using GlieseOS.Settings;

namespace GlieseOS.Network;

/// <summary>
/// The network as the apps' system reaches it. What gives the card its address runs on a thread
/// of its own (<see cref="NetworkLink"/>); this downloads.
/// <para>
/// A download is an HTTP GET, through Cosmos.Network.Http. Over https:// the server proves
/// itself with a certificate that leads to one of Mozilla's roots, which that library carries,
/// and that names the host: a server that does not is not listened to. The certificate's dates
/// are checked against the machine's clock.
/// </para>
/// <para>
/// The device waits until the answer is whole, or until the server has been silent for
/// <see cref="s_timeout"/>. The answer comes a part at a time, and the caller is told of each.
/// </para>
/// </summary>
internal sealed class SystemNetwork : INetwork
{
    private const string UserAgent = "GlieseOS";

    /// <summary>The status of an answer that holds what was asked for.</summary>
    private const int Ok = 200;

    /// <summary>How long a download waits for an address that was asked for, and how often it looks.</summary>
    private const int AddressMilliseconds = 5000;
    private const int LookMilliseconds = 100;

    /// <summary>How long a server may stay silent before a download fails.</summary>
    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(15);

    public DownloadResult Download(string url, int maxBytes, Action<int, int>? progress, out byte[] body)
    {
        body = [];
        if (!IsOn())
        {
            return DownloadResult.NoNetwork;
        }

        // TLS 1.3 and 1.2: the library offers 1.2 alone unless told.
        HttpClient client = new()
        {
            Timeout = s_timeout,
            SslProtocols = SslProtocols.None
        };
        client.DefaultRequestHeaders.Add("User-Agent", UserAgent);

        NetworkTurn.Take();
        try
        {
            return Get(client, url, maxBytes, progress, out body);
        }
        finally
        {
            NetworkTurn.Give();
            client.Dispose();
        }
    }

    public void UseAddress(AddressSettings address)
    {
        NetworkLink.Use(address);
    }

    public LinkStatus ReadLink()
    {
        return NetworkLink.Status;
    }

    public NetworkConfiguration ReadConfiguration()
    {
        LinkStatus status = NetworkLink.Status;
        return new NetworkConfiguration
        {
            Device = status.Network,
            MacAddress = status.MacAddress,
            Address = status.Address,
            SubnetMask = status.SubnetMask,
            Gateway = status.Gateway,
            DnsServer = status.DnsServer
        };
    }

    /// <summary>Whether the card has its address, once the server that is being asked for one had the time to answer.</summary>
    private static bool IsOn()
    {
        for (int waited = 0; NetworkLink.Status.State == LinkState.Asking && waited < AddressMilliseconds; waited += LookMilliseconds)
        {
            Thread.Sleep(LookMilliseconds);
        }

        return NetworkLink.Status.State == LinkState.On;
    }

    private static DownloadResult Get(HttpClient client, string url, int maxBytes, Action<int, int>? progress, out byte[] body)
    {
        body = [];
        HttpResponseMessage response;
        try
        {
            // The head alone: the body is copied below, into a buffer that has a bound.
            response = client.Get(url, HttpCompletionOption.ResponseHeadersRead);
        }
        catch (Exception ex)
        {
            // Everything a connection fails of comes as an exception, of the library, of the
            // sockets or of TLS: a name that was not found, a server that took no connection,
            // a certificate that was not accepted, an answer that is no HTTP.
            Report($"{url}: {Innermost(ex)}");
            return DownloadResult.Unreachable;
        }

        int status = (int)response.StatusCode;
        if (status != Ok)
        {
            Report($"{url}: {status} {response.ReasonPhrase}");
            response.Dispose();
            return DownloadResult.Refused;
        }

        HttpContent? content = response.Content;
        if (content is null)
        {
            response.Dispose();
            return DownloadResult.Done;
        }

        if (content.Headers.ContentLength > maxBytes)
        {
            Report($"{url}: {content.Headers.ContentLength} bytes, and {maxBytes} are taken at most");
            response.Dispose();
            return DownloadResult.TooLarge;
        }

        // The library copies the body four kilobytes at a time: the buffer tells of each.
        int expected = (int)Math.Clamp(content.Headers.ContentLength, 0, maxBytes);
        BoundedBuffer buffer = new(maxBytes, progress is null ? null : received => progress(received, expected));
        try
        {
            content.CopyTo(buffer);
        }
        catch (Exception ex)
        {
            // The server sent more than it said, or the connection ended before the body did.
            Report(buffer.Overflowed ? $"{url}: more than {maxBytes} bytes" : $"{url}: {Innermost(ex)}");
            response.Dispose();
            return buffer.Overflowed ? DownloadResult.TooLarge : DownloadResult.Unreachable;
        }

        response.Dispose();
        body = buffer.ToArray();
        return DownloadResult.Done;
    }

    /// <summary>What the exception at the bottom of a failure says: the library wraps the cause.</summary>
    private static string Innermost(Exception ex)
    {
        while (ex.InnerException is not null)
        {
            ex = ex.InnerException;
        }

        return ex.Message;
    }

    private static void Report(string what)
    {
        AppLog.Write("GlieseOS", $"network: {what}");
    }
}
