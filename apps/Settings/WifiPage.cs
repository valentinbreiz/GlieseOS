// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System.Collections.Generic;
using GlieseOS.Sdk;

namespace SettingsApp;

/// <summary>
/// The WiFi's page: the networks around, the one the device is on first. A tap on one joins it,
/// once its password is typed the first time; a tap on one the device knows asks whether to join
/// it or to forget it, and on the one it is on, whether to leave it. The device joins on its own
/// time: the page looks at how it goes, and says what came of it.
/// </summary>
internal static class WifiPage
{
    /// <summary>How often the page looks at what the device does, and how often it has it look around again.</summary>
    private const int LookPeriod = 300;
    private const int LooksBetween = 50;

    /// <summary>The weakest a network is heard to have two of its arcs lit, and three, in dBm.</summary>
    private const int Fair = -75;
    private const int Strong = -60;

    private static Element s_note;
    private static Element s_list;
    private static Element s_password;

    private static WifiNetwork[] s_networks = [];

    /// <summary>The network a tap chose, while its dialog is open and until it is joined.</summary>
    private static WifiNetwork s_chosen;

    /// <summary>Whether the page is shown, and whether it waits to say what comes of a join.</summary>
    private static bool s_open;
    private static bool s_joining;

    /// <summary>What the page shows, as it was last seen, and how long ago the device was asked to look around.</summary>
    private static string s_seen = string.Empty;
    private static int s_since;

    /// <summary>Finds the page's elements and asks for its events. Once, when the app starts.</summary>
    public static void Start()
    {
        s_note = App.Find("wifi-note");
        s_list = App.Find("wifi-list");
        s_password = App.Find("wifi-password-field");
        s_password.SetKeys(FieldKeys.Password);
        App.On("wifi-network", OnNetwork);
        App.On("wifi-look", Wifi.Look);
        App.On("wifi-password", OnPassword);
        App.On("wifi-join", () => Join(string.Empty));
        App.On("wifi-leave", Wifi.Leave);
        App.On("wifi-forget", OnForget);
        App.On("wifi-retype", AskPassword);
        App.Every(LookPeriod, OnLook);
    }

    /// <summary>The page is about to be shown.</summary>
    public static void Open()
    {
        s_open = true;
        s_since = 0;
        Wifi.Look();
        Fill(Wifi.Status);
    }

    /// <summary>The page is left. What the device is at goes on.</summary>
    public static void Leave()
    {
        s_open = false;
        s_joining = false;
    }

    private static void OnLook()
    {
        if (!s_open)
        {
            return;
        }

        WifiStatus status = Wifi.Status;
        if (status.Looking || status.State == WifiState.Joining)
        {
            s_since = 0;
        }
        else if (++s_since >= LooksBetween)
        {
            s_since = 0;
            Wifi.Look();
        }

        if (SeenOf(status) != s_seen)
        {
            Fill(status);
        }

        if (s_joining && status.State != WifiState.Joining)
        {
            s_joining = false;
            Tell(status);
        }
    }

    /// <summary>What came of a join, when it is not that the device is on the network, which the page shows.</summary>
    private static void Tell(WifiStatus status)
    {
        if (status.State == WifiState.On || status.Network != s_chosen.Id)
        {
            return;
        }

        if (status.Problem == WifiProblem.Password)
        {
            Element dialog = App.Find("wifi-wrong-dialog");
            dialog.SetText($"{s_chosen.Name} did not take the password.");
            dialog.Show();
            return;
        }

        Notice(status.Problem == WifiProblem.NotHeard
            ? $"{s_chosen.Name} is out of reach."
            : $"{s_chosen.Name} did not let the device in.");
    }

    /// <summary>A network was tapped.</summary>
    private static void OnNetwork()
    {
        int index = s_list.SelectedIndex;
        if (index < 0 || index >= s_networks.Length)
        {
            return;
        }

        s_chosen = s_networks[index];
        s_list.SelectedIndex = -1;
        WifiStatus status = Wifi.Status;
        if (status.State is WifiState.On or WifiState.Joining && status.Network == s_chosen.Id)
        {
            Ask("wifi-on-dialog", s_chosen.Name);
        }
        else if (s_chosen.Known)
        {
            Ask("wifi-known-dialog", s_chosen.Name);
        }
        else if (s_chosen.Access == WifiAccess.Password)
        {
            s_password.SetText(string.Empty);
            AskPassword();
        }
        else if (s_chosen.Access == WifiAccess.Open)
        {
            Ask("wifi-open-dialog", $"{s_chosen.Name} has no password: who is near can read what goes over it.");
        }
        else
        {
            Notice($"{s_chosen.Name} has a security the system does not have yet.");
        }
    }

    private static void OnForget()
    {
        Wifi.Forget(s_chosen.Id);
        Fill(Wifi.Status);
    }

    /// <summary>The password's dialog. After one that was refused, it holds what was typed.</summary>
    private static void AskPassword()
    {
        s_password.SetHint("Password");
        Ask("wifi-password-dialog", $"The password of {s_chosen.Name}.");
    }

    private static void OnPassword()
    {
        string typed = s_password.GetText();
        if (typed.Length == 0)
        {
            return;
        }

        if (typed.Length is < Wifi.ShortestPassword or > Wifi.LongestPassword)
        {
            Element dialog = App.Find("wifi-wrong-dialog");
            dialog.SetText($"A WiFi password has {Wifi.ShortestPassword} to {Wifi.LongestPassword} characters, and this one {typed.Length}.");
            dialog.Show();
            return;
        }

        Join(typed);
    }

    private static void Join(string password)
    {
        if (!Wifi.Join(s_chosen.Id, password))
        {
            Notice($"{s_chosen.Name} cannot be joined.");
            return;
        }

        s_joining = true;
        Fill(Wifi.Status);
    }

    private static void Fill(WifiStatus status)
    {
        s_seen = SeenOf(status);
        s_networks = Wifi.Networks();
        s_note.SetText(status.State switch
        {
            WifiState.On => $"Connected to {status.Name}.",
            WifiState.Joining => $"Connecting to {status.Name}...",
            _ => status.Looking && s_networks.Length > 0 ? "Not connected. Looking around..." : "Not connected."
        });

        List<ListRow> rows = [];
        foreach (WifiNetwork network in s_networks)
        {
            rows.Add(new ListRow(IconOf(network.Signal), network.Name, NoteOf(network, status), string.Empty));
        }

        s_list.SetRows(rows);
        s_list.SetText(status.Looking || status.Looks == 0 ? "Looking for networks..." : "No network around.");
    }

    private static string SeenOf(WifiStatus status)
    {
        return $"{(int)status.State} {status.Network} {(int)status.Problem} {status.Looking} {status.Looks}";
    }

    private static RowIcon IconOf(int signal)
    {
        return signal >= Strong ? RowIcon.WifiStrong : signal >= Fair ? RowIcon.WifiFair : RowIcon.WifiWeak;
    }

    /// <summary>What a row says under the network's name.</summary>
    private static string NoteOf(WifiNetwork network, WifiStatus status)
    {
        if (network.Id == status.Network && status.State == WifiState.On)
        {
            return "Connected";
        }

        if (network.Id == status.Network && status.State == WifiState.Joining)
        {
            return "Connecting...";
        }

        return network.Known ? "Known" : network.Access switch
        {
            WifiAccess.Open => "Open",
            WifiAccess.Password => "Password",
            _ => "Not supported"
        };
    }

    private static void Ask(string dialog, string text)
    {
        Element element = App.Find(dialog);
        element.SetText(text);
        element.Show();
    }

    private static void Notice(string text)
    {
        Ask("wifi-notice", text);
    }
}
