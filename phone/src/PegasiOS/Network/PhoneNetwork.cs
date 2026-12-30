// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;
using System.Collections.Generic;
using System.Security.Authentication;
using Cosmos.Kernel.System.Diagnostics;
using Cosmos.Kernel.System.Network;
using Cosmos.Network.Http;
using PegasiOS.Settings;

namespace PegasiOS.Network;

/// <summary>
/// The phone's network: the first network device the kernel found, which takes its address
/// from a DHCP server the first time something needs it, and not before: a download, or an
/// app that reads how the network is set. When the user set an address by hand, the device
/// has it from the moment the setting is given (<see cref="UseAddress"/>), and no server is
/// asked.
/// <para>
/// A download is an HTTP GET, through Cosmos.Network.Http. Over https:// the server proves
/// itself with a certificate that leads to one of Mozilla's roots, which that library carries,
/// and that names the host: a server that does not is not listened to.
/// </para>
/// <para>
/// The kernel has one loop, and a download runs on it: the phone waits until the answer is
/// whole, or until the server has been silent for <see cref="s_timeout"/>. The answer comes
/// a part at a time, and the caller is told of each.
/// </para>
/// </summary>
internal sealed class PhoneNetwork : INetwork
{
    private const string UserAgent = "PegasiOS";

    /// <summary>The status of an answer that holds what was asked for.</summary>
    private const int Ok = 200;

    /// <summary>How long a server may stay silent before a download fails.</summary>
    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(15);

    /// <summary>Whether the phone asked a DHCP server for an address since it started.</summary>
    private bool _asked;

    /// <summary>Whether the device has the address the user set by hand.</summary>
    private bool _fixed;

    public DownloadResult Download(string url, int maxBytes, Action<int, int>? progress, out byte[] body)
    {
        body = [];
        if (!Connect())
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

        DownloadResult result = Get(client, url, maxBytes, progress, out body);
        client.Dispose();
        return result;
    }

    public NetworkConfiguration ReadConfiguration()
    {
        if (NetworkManager.DeviceCount == 0)
        {
            return new NetworkConfiguration();
        }

        // A download asks for an address each time the phone has none. Reading asks once: a
        // screen that shows how the network is set does not wait again for a server that
        // did not answer.
        if (!_asked)
        {
            Connect();
        }

        IPConfig? config = NetworkManager.Primary.IPConfig;
        IReadOnlyList<Address> servers = DnsConfig.Nameservers;
        return new NetworkConfiguration
        {
            Device = NetworkManager.Name ?? string.Empty,
            MacAddress = NetworkManager.MacAddress?.ToString() ?? string.Empty,
            Address = Text(config?.Address),
            SubnetMask = Text(config?.SubnetMask),

            // A lease that names no gateway leaves it at 0.0.0.0.
            Gateway = Text(config is null || config.DefaultGateway.IsZero ? null : config.DefaultGateway),
            DnsServer = Text(servers.Count == 0 ? null : servers[0])
        };
    }

    public void UseAddress(AddressSettings address)
    {
        if (NetworkManager.DeviceCount == 0)
        {
            // The setting is kept all the same: the phone has no device to give it to.
            return;
        }

        if (address.Automatic)
        {
            if (_fixed)
            {
                // The address set by hand goes, and the next thing that needs the network asks
                // a server for one.
                NetworkStack.RemoveAllConfigIP();
                ClearNameservers();
                _fixed = false;
                _asked = false;
                Report("the address set by hand is removed: a DHCP server will give one");
            }

            return;
        }

        IPConfig.Enable(
            NetworkManager.Primary,
            ToAddress(address.Address),
            ToAddress(address.SubnetMask),
            address.Gateway.Length == 0 ? Address4.Zero : ToAddress(address.Gateway));

        ClearNameservers();
        if (address.DnsServer.Length > 0)
        {
            DnsConfig.Add(ToAddress(address.DnsServer));
        }

        _fixed = true;
        Report($"{NetworkManager.Name}, address {address.Address} set by hand");
    }

    /// <summary>An address the setting holds, which <see cref="AddressSettings.IsValidManual"/> accepted.</summary>
    private static Address4 ToAddress(string text)
    {
        AddressSettings.TryParse(text, out uint value);
        return new Address4(value);
    }

    /// <summary>Forgets every DNS server: the ones a server's lease gave, or the one set by hand.</summary>
    private static void ClearNameservers()
    {
        // A copy: removing one changes the list the configuration hands out.
        IReadOnlyList<Address> servers = DnsConfig.Nameservers;
        Address[] known = new Address[servers.Count];
        for (int i = 0; i < known.Length; i++)
        {
            known[i] = servers[i];
        }

        for (int i = 0; i < known.Length; i++)
        {
            DnsConfig.Remove(known[i]);
        }
    }

    /// <summary>An address as it is written, empty for none.</summary>
    private static string Text(Address? address)
    {
        return address?.ToString() ?? string.Empty;
    }

    /// <summary>
    /// Gives the network device an address, the first time: the whole DHCP exchange, which
    /// waits five seconds for each answer.
    /// </summary>
    /// <returns>False when the phone has no network device, or no server gave it an address.</returns>
    private bool Connect()
    {
        if (NetworkManager.DeviceCount == 0)
        {
            Report("no device");
            return false;
        }

        if (NetworkManager.Primary.IPConfig is not null)
        {
            return true;
        }

        _asked = true;
        try
        {
            int waited = new DhcpClient().SendDiscoverPacket();
            IPConfig? config = NetworkManager.Primary.IPConfig;
            if (waited < 0 || config is null)
            {
                Report("no address: no DHCP server answered");
                return false;
            }

            Report($"{NetworkManager.Name}, address {config.Address}");
            return true;
        }
        catch (InvalidOperationException ex)
        {
            // The device went away, or the server's answer names no address.
            Report($"no address: {ex.Message}");
            return false;
        }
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
        Log.WriteString("[PegasiOS] network: ");
        Log.WriteString(what);
        Log.WriteString("\n");
    }
}
