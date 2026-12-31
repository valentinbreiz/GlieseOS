using System;
using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using GlieseOS.Drivers;
using GlieseOS.Drivers.Bluetooth;
using GlieseOS.Drivers.Bluetooth.Link;
using GlieseOS.Notifications;

namespace GlieseOS.Tests;

/// <summary>
/// The watch's side of a link, with a Bluetooth controller at the end of a socket in the place
/// of its chip: <c>phone.py</c> starts it, and is the phone. It writes what happens on its
/// output, a word and a value a line, and reads a few orders on its input.
/// </summary>
internal static class LinkRun
{
    /// <summary>How often the watch's worker has a look, as in the kernel.</summary>
    private const int PeriodMilliseconds = 10;

    /// <summary>The address the watch's chip gives itself, made up.</summary>
    private static readonly byte[] s_chipAddress = [0x5E, 0x4D, 0x3C, 0x2B, 0x1A, 0x02];

    /// <param name="port">Where the controller listens on this machine.</param>
    /// <param name="record">Where the session is written down, null for one that is not. Its random numbers are then the controller's alone.</param>
    public static int Run(int port, string? record)
    {
        using SocketLine socket = new("127.0.0.1", port);
        RecordingLine line = new(socket);
        RandomFiller random = record is null ? RandomNumberGenerator.Fill : static bytes => bytes.Clear();
        long start = Stopwatch.GetTimestamp();
        PhoneLink link = new(new HciPort(line, new MachineDelay()), s_chipAddress, "Espruino Gliese", random, new Output(), () => (ulong)Stopwatch.GetElapsedTime(start).TotalMicroseconds);
        NotificationBook book = new(static () => Environment.TickCount64);
        PhoneFeed feed = new(book);
        feed.Join(link);
        link.Service.LineCame = text =>
        {
            Say("line", Encoding.Latin1.GetString(text));
            feed.Take(text);
        };
        int revision = book.Revision;

        string? order = null;
        Thread reader = new(() =>
        {
            while (Console.ReadLine() is string read)
            {
                Volatile.Write(ref order, read);
            }

            Volatile.Write(ref order, "end");
        })
        {
            IsBackground = true,
        };
        reader.Start();

        string? failure = link.Start();
        Say("start", failure ?? "ok");
        string? code = null;
        string state = string.Empty;
        while (failure is null)
        {
            failure = link.Step();
            if (link.Code != code)
            {
                code = link.Code;
                Say("code", code ?? "none");
            }

            string now = link.IsTrusted ? "trusted" : link.IsConnected ? "connected" : "alone";
            if (now != state)
            {
                state = now;
                Say("state", $"{state}, end {link.LastEnd:X2}, missing {link.KeysMissing}, failure {link.Pairing.LastFailure:X2}");
            }

            if (book.Revision != revision)
            {
                revision = book.Revision;
                Say("book", string.Join(" / ", Array.ConvertAll(book.All(), one => $"{one.Id}|{one.App}|{one.Title}|{one.Text.Replace('\n', '~')}")));
            }

            string? asked = Interlocked.Exchange(ref order, null);
            if (asked == "end")
            {
                if (record is not null)
                {
                    line.Save(record);
                }

                Say("counts", $"dropped {link.Packets?.Dropped} refused {link.Packets?.Refused} noise {link.Port.Noise} lost {link.Port.Lost} draws {link.Random.Draws}/{link.Random.Failures}");
                return 0;
            }

            if (asked == "decline")
            {
                link.Decline();
            }
            else if (asked is "on" or "off")
            {
                link.Turn(asked == "on");
            }
            else if (asked == "forget")
            {
                link.Forget();
            }
            else if (asked == "dismiss all")
            {
                book.DismissAll();
            }
            else if (asked is not null && asked.StartsWith("dismiss ", StringComparison.Ordinal))
            {
                book.Dismiss(int.Parse(asked.AsSpan(8), CultureInfo.InvariantCulture));
            }
            else if (asked is not null && asked.StartsWith("tell ", StringComparison.Ordinal))
            {
                Say("told", link.Tell(Encoding.Latin1.GetBytes(asked[5..] + "\r\n")) ? "yes" : "no");
            }

            Thread.Sleep(PeriodMilliseconds);
        }

        Say("over", failure);
        return 1;
    }

    private static void Say(string word, string value)
    {
        Console.WriteLine($"{word} {value}");
        Console.Out.Flush();
    }

    /// <summary>Waits by the machine's own time.</summary>
    private sealed class MachineDelay : IDelay
    {
        public void Wait(uint microseconds)
        {
            long until = Stopwatch.GetTimestamp() + (microseconds * Stopwatch.Frequency / 1000000);
            while (Stopwatch.GetTimestamp() < until)
            {
                Thread.SpinWait(8);
            }
        }

        public uint Pause(uint microseconds)
        {
            Wait(microseconds);
            return microseconds;
        }
    }

    private sealed class Output : IDriverLog
    {
        public void Stage(string text)
        {
            Say("stage", text);
        }
    }
}
