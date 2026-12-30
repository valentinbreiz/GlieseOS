using System;
using System.Buffers.Binary;
using System.Diagnostics;
using System.Security.Cryptography;
using Cosmos.Kernel.System.Network;
using GlieseOS.Apps;

namespace GlieseOS.Network;

/// <summary>
/// The time, asked of a time server of the network (SNTP, RFC 4330): the device's own clock
/// starts in 2018, and a server's certificate is not valid that early. A reply is taken when it
/// is a server's, repeats the number the question had, and is not from before this was written.
/// </summary>
internal static class NetworkTime
{
    private const int Port = 123;
    private const int DnsMilliseconds = 3000;
    private const int ReplyMilliseconds = 2000;

    // A message, and where its fields are.
    private const int MessageSize = 48;
    private const int StratumOffset = 1;
    private const int OriginateOffset = 24;
    private const int TransmitOffset = 40;
    private const int NumberSize = 8;

    /// <summary>Version 4, from a client.</summary>
    private const byte Question = 0x23;
    private const int ModeMask = 7;
    private const int ServerMode = 4;
    private const int LeapShift = 6;
    private const int NotSynchronized = 3;
    private const int MaxStratum = 15;

    /// <summary>What a count of seconds is under once it started again from 0, in 2036.</summary>
    private const uint FirstHalf = 0x80000000;
    private const long SecondsInEra = 0x100000000;

    private static readonly string[] s_servers = ["time.cloudflare.com", "pool.ntp.org"];
    private static readonly DateTime s_origin = new(1900, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime s_earliest = new(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);

    /// <summary>Asks each server in turn, and waits for its answer.</summary>
    /// <param name="utc">Takes the time now.</param>
    /// <param name="server">Takes the name of the server that gave it.</param>
    /// <returns>False when none answered.</returns>
    public static bool TryAsk(out DateTime utc, out string server)
    {
        for (int i = 0; i < s_servers.Length; i++)
        {
            Address? address = Resolve(s_servers[i]);
            if (address is not null && TryAsk(address, out utc))
            {
                server = s_servers[i];
                Write($"from {server}");
                return true;
            }
        }

        Write("no server answered");
        utc = default;
        server = string.Empty;
        return false;
    }

    private static Address? Resolve(string name)
    {
        if (DnsConfig.Nameservers.Count == 0)
        {
            return null;
        }

        NetworkTurn.Take();
        try
        {
            using DnsClient client = new();
            client.Connect(DnsConfig.Nameservers[0]);
            client.SendQuery(name);
            return client.Receive(DnsMilliseconds);
        }
        finally
        {
            NetworkTurn.Give();
        }
    }

    private static bool TryAsk(Address address, out DateTime utc)
    {
        utc = default;
        byte[] question = new byte[MessageSize];
        question[0] = Question;
        RandomNumberGenerator.Fill(question.AsSpan(TransmitOffset, NumberSize));

        using UdpClient client = new(UdpClient.GetDynamicPort());
        client.Connect(address, Port);
        long asked = Stopwatch.GetTimestamp();
        client.Send(question);
        EndPoint source = new(Address4.Zero, 0);
        byte[]? reply = client.Receive(ref source, ReplyMilliseconds);
        TimeSpan took = Stopwatch.GetElapsedTime(asked);
        if (reply is null || !IsAnswer(reply, question))
        {
            return false;
        }

        // The server's time when it answered, and half the way there and back.
        uint seconds = BinaryPrimitives.ReadUInt32BigEndian(reply.AsSpan(TransmitOffset));
        uint fraction = BinaryPrimitives.ReadUInt32BigEndian(reply.AsSpan(TransmitOffset + sizeof(uint)));
        long since = seconds < FirstHalf ? seconds + SecondsInEra : seconds;
        utc = s_origin.AddTicks((since * TimeSpan.TicksPerSecond) + (fraction * TimeSpan.TicksPerSecond / SecondsInEra) + (took.Ticks / 2));
        return utc >= s_earliest;
    }

    private static bool IsAnswer(byte[] reply, byte[] question)
    {
        return reply.Length >= MessageSize
            && (reply[0] & ModeMask) == ServerMode
            && reply[0] >> LeapShift != NotSynchronized
            && reply[StratumOffset] is > 0 and <= MaxStratum
            && reply.AsSpan(OriginateOffset, NumberSize).SequenceEqual(question.AsSpan(TransmitOffset, NumberSize));
    }

    private static void Write(string text)
    {
        AppLog.Write("GlieseOS", $"time: {text}");
    }
}
