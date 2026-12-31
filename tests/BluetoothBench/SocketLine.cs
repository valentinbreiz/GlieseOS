using System;
using System.Net.Sockets;
using GlieseOS.Drivers.Serial;

namespace GlieseOS.Tests;

/// <summary>A serial line that is a socket: a Bluetooth controller in another program is at its other end.</summary>
internal sealed class SocketLine : ISerialLine, IDisposable
{
    private readonly TcpClient _client;
    private readonly NetworkStream _stream;

    public SocketLine(string host, int port)
    {
        _client = new TcpClient(host, port) { NoDelay = true };
        _stream = _client.GetStream();
    }

    /// <inheritdoc/>
    public uint BitsPerSecond => 3000000;

    /// <inheritdoc/>
    public string Condition => "a socket";

    /// <inheritdoc/>
    public bool CanRun(uint bitsPerSecond)
    {
        return true;
    }

    /// <inheritdoc/>
    public void Rest()
    {
    }

    /// <inheritdoc/>
    public string? Open(uint bitsPerSecond)
    {
        return null;
    }

    /// <inheritdoc/>
    public bool Write(ReadOnlySpan<byte> data)
    {
        _stream.Write(data);
        return true;
    }

    /// <inheritdoc/>
    public int Read(Span<byte> into)
    {
        return _stream.DataAvailable ? _stream.Read(into) : 0;
    }

    public void Dispose()
    {
        _client.Dispose();
    }
}
