using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using GlieseOS.Drivers.Bench.Models;
using GlieseOS.Drivers.Bluetooth;
using GlieseOS.Drivers.Bluetooth.Link;
using GlieseOS.Notifications;

namespace GlieseOS.Tests;

/// <summary>A link with a phone that is not GlieseOS's, written down by <c>phone.py</c> and played again: the watch must say each byte it said then.</summary>
internal static class SessionChecks
{
    /// <summary>The address the chip gave itself in the session, made up.</summary>
    public static byte[] ChipAddress => [0x5E, 0x4D, 0x3C, 0x2B, 0x1A, 0x02];

    public static void Run()
    {
        Check.Case("A link that took place, played again");
        LinkSession session = new(File.ReadAllText("session.txt"));
        FakeDelay delay = new();
        PhoneLink link = new(new HciPort(new SessionLine(session, delay), delay), ChipAddress, "Espruino Gliese", static bytes => bytes.Clear(), new ListLog(), () => delay.Total);
        List<string> lines = [];
        NotificationBook book = new(static () => 0);
        PhoneFeed feed = new(book);
        feed.Join(link);
        link.Service.LineCame = line =>
        {
            lines.Add(Encoding.Latin1.GetString(line));
            feed.Take(line);
        };

        bool mayCome = false;
        session.PhoneMayCome = () => mayCome;
        Check.Null(link.Start(), "the watch is on the air");
        for (int i = 0; i < 100; i++)
        {
            link.Step();
            delay.Wait(10000);
        }

        Check.That(!link.IsConnected && link.Links == 0, "it waits for a phone");
        mayCome = true;
        string? code = null;
        int stepsWithCode = 0;
        string? failure = null;
        for (int i = 0; i < 3000 && failure is null && !session.IsOver && session.DiffersAt < 0; i++)
        {
            failure = link.Step();
            code ??= link.Code;
            stepsWithCode += link.Code is null ? 0 : 1;
            delay.Wait(10000);
        }

        Check.Null(failure, "the watch stays on the air");
        Check.Equal(-1, session.DiffersAt, $"every byte is the one of then ({session.Same})");
        Check.That(session.IsOver, "to the end");
        Check.That(code?.Length == 6 && stepsWithCode is > 350 and < 450, $"the code was there while it was typed ({stepsWithCode} looks)");
        Check.Null(link.Code, "and is not any more");
        Check.Equal(2, link.Links, "the phone came twice");
        Check.That(link.IsTrusted && link.HasPhone, "and is trusted at the end");
        Check.Equal(4, lines.Count, "its lines came");
        Check.That(lines.Count == 4 && lines[2].EndsWith("A long message. \"})", StringComparison.Ordinal), "the long one whole");
        Check.That(book.All() is [{ Title: "Zoé", App: "Messages" } last, { Title: "Someone" }] && last.Text.EndsWith("crêpe.\nÀ tout à l'heure", StringComparison.Ordinal), "and its two notifications are kept, the last one first");
        Check.Equal(1, link.Pairing.Successes, "after one pairing");
        Check.Equal(0, link.Pairing.Failures + link.KeysMissing + link.Packets!.Dropped + link.Port.Noise, "and nothing went wrong");
    }
}
