using System;
using System.Collections.Generic;
using System.Text;
using Cosmos.Kernel.System.Diagnostics;
using GlieseOS.Drivers.Wifi;
using GlieseOS.Drivers.Wifi.Wpa;
using GlieseOS.Storage;

namespace GlieseOS.Network;

/// <summary>
/// The WiFi networks as the device's user sees them: the ones around, the one it is on, the ones
/// it knows. An app chooses among them through the "wifi" interface. The chip is on a thread of
/// its own (<see cref="WifiRadio"/>): nothing here waits for it, and all of it is the kernel's
/// loop's.
/// </summary>
internal static class WifiNetworks
{
    private static readonly WifiChoices s_choices = new();
    private static WifiBook? s_book;

    /// <summary>The network the build was told, which no storage keeps; null for none, or once it was forgotten.</summary>
    private static WifiKnownNetwork? s_built;

    /// <summary>The network the user chose, until it is known: once the device is on it. Null for none.</summary>
    private static WifiKnownNetwork? s_chosen;

    /// <summary>
    /// How the chip is, and what came of what was asked of it. What it was asked and did not
    /// start on yet, being at something else, is said as if it had: the network chosen is being
    /// joined from the moment it is.
    /// </summary>
    public static WifiReport Report
    {
        get
        {
            WifiRequest? waiting = WifiRadio.Waiting;
            WifiReport report = WifiRadio.Report;
            if (waiting is null || waiting.Kind == WifiRequestKind.Look || report.State == WifiRadioState.Absent)
            {
                return report;
            }

            bool joins = waiting.Kind == WifiRequestKind.Join;
            return new WifiReport
            {
                State = joins ? WifiRadioState.Joining : WifiRadioState.Off,
                Network = joins ? waiting.Networks[0] : null,
                IsLooking = report.IsLooking,
                Looks = report.Looks,
                Heard = report.Heard,
                Joins = report.Joins
            };
        }
    }

    /// <summary>The networks around that can be chosen, the one the device is on first.</summary>
    public static List<WifiChoice> Around
    {
        get
        {
            WifiReport report = Report;
            return s_choices.Of(report.Heard, report.AccessPoint, name => Known(name) is not null);
        }
    }

    /// <summary>Reads the networks the device knows, and has it join the one of them heard best. Call it once, before the kernel's loop.</summary>
    public static void Start(IFileStore storage)
    {
        s_book = new WifiBook(storage);
        int passedOver = s_book.Load();
        if (passedOver != 0)
        {
            Write($"{WifiBook.FilePath}: {passedOver} lines name no network");
        }

        s_built = WifiNetworkFile.Load(out string why);
        if (why.Length != 0)
        {
            Write(why);
        }

        List<WifiKnownNetwork> known = [.. s_book.Networks];
        if (s_built is not null && s_book.Find(s_built.Name) is null)
        {
            known.Add(s_built);
        }

        // A device with no WiFi has nothing to join them with, and its card is another one.
        if (WifiRadio.Report.State == WifiRadioState.Absent)
        {
            return;
        }

        if (known.Count == 0)
        {
            WifiStatus.Problem = "no network is chosen";
            return;
        }

        WifiRadio.Join([.. known]);
    }

    /// <summary>Knows the network the user chose once the device is on it. The kernel's loop calls it at each pass.</summary>
    public static void Step()
    {
        if (s_chosen is null)
        {
            return;
        }

        WifiReport report = Report;
        if (!ReferenceEquals(report.Network, s_chosen))
        {
            return;
        }

        if (report.State == WifiRadioState.On)
        {
            bool kept = s_book?.Add(s_chosen) == true;
            Write($"{WifiNetwork.Readable(s_chosen.Name)} is known from now on{(kept ? string.Empty : ", and not kept: the storage refused it")}");
            s_chosen = null;
        }
        else if (report.State == WifiRadioState.Off && report.Problem != WifiProblem.None)
        {
            s_chosen = null;
        }
    }

    /// <summary>The number of the network the chip is on, is joining or did not join. 0 for none.</summary>
    public static int IdOf(WifiReport report)
    {
        return report.Network is null ? 0 : s_choices.IdOf(report.Network.Name);
    }

    /// <summary>Has the device join a network.</summary>
    /// <param name="id">Its number among those around (<see cref="WifiChoice.Id"/>).</param>
    /// <param name="password">Its password, empty for an open network and for one the device knows.</param>
    /// <returns>False, with nothing asked, when no network has that number, when the text is no password, and when the network needs one the device does not know.</returns>
    public static bool Join(int id, string password)
    {
        if (s_choices.NameOf(id) is not byte[] name)
        {
            return false;
        }

        if (password.Length == 0 && Known(name) is WifiKnownNetwork known)
        {
            s_chosen = null;
            WifiRadio.Join([known]);
            return true;
        }

        byte[] typed = Encoding.UTF8.GetBytes(password);
        if (typed.Length == 0 ? !IsOpen(id) : typed.Length is < WpaKeys.ShortestPassphrase or > WpaKeys.LongestPassphrase)
        {
            return false;
        }

        s_chosen = new WifiKnownNetwork(name, typed);
        WifiRadio.Join([s_chosen]);
        return true;
    }

    /// <summary>Has the device leave the network it is on. It stays on none until one is chosen, or until it starts again.</summary>
    public static void Leave()
    {
        s_chosen = null;
        WifiRadio.Leave();
    }

    /// <summary>Forgets a network, which the device leaves when it is on it.</summary>
    public static void Forget(int id)
    {
        if (s_choices.NameOf(id) is not byte[] name)
        {
            return;
        }

        if (s_built is not null && name.AsSpan().SequenceEqual(s_built.Name))
        {
            s_built = null;
        }

        s_book?.Remove(name);
        Write($"{WifiNetwork.Readable(name)} is forgotten");
        WifiReport report = Report;
        if (report.State != WifiRadioState.Off && report.Network is not null && name.AsSpan().SequenceEqual(report.Network.Name))
        {
            Leave();
        }
    }

    private static WifiKnownNetwork? Known(byte[] name)
    {
        return s_book?.Find(name) ?? (s_built is not null && name.AsSpan().SequenceEqual(s_built.Name) ? s_built : null);
    }

    private static bool IsOpen(int id)
    {
        List<WifiChoice> around = Around;
        for (int i = 0; i < around.Count; i++)
        {
            if (around[i].Id == id)
            {
                return around[i].Access == WifiAccess.Open;
            }
        }

        return false;
    }

    private static void Write(string text)
    {
        Log.WriteString("[GlieseOS] wifi: ");
        Log.WriteString(text);
        Log.WriteString("\n");
    }
}
