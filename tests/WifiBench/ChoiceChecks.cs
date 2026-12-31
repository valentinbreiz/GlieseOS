using System;
using System.Collections.Generic;
using System.Text;
using GlieseOS.Drivers.Bench.Models;
using GlieseOS.Drivers.Wifi;
using GlieseOS.Drivers.Wifi.Wpa;
using GlieseOS.Network;
using GlieseOS.Storage;

namespace GlieseOS.Tests;

/// <summary>
/// What a user does with the networks around: joins one, leaves it, takes another, looks around
/// while on one. The station does it against the models; the list the user chooses in and the
/// networks the device knows are checked as they are. The thread that has the station do it
/// (WifiCard) is not here: the kernel's bench runs it.
/// </summary>
internal static class ChoiceChecks
{
    public static void Run()
    {
        OpenNetworks();
        LeavesAndTakesAnother();
        LooksAroundOnANetwork();
        ListOfNetworks();
        Names();
        KnownNetworks();
        KeysAreNoApps();
    }

    private static WifiKnownNetwork Named(string name, string passphrase = ModelAccessPoint.BenchPassphrase)
    {
        return new WifiKnownNetwork(Encoding.UTF8.GetBytes(name), Encoding.UTF8.GetBytes(passphrase));
    }

    private static string? Serve(WifiRig rig, List<byte[]> handed, int passes = 40)
    {
        for (int i = 0; i < passes; i++)
        {
            if (rig.Wifi.Serve(packet => handed.Add(packet.ToArray())) is string ended)
            {
                return ended;
            }

            rig.Delay.Wait(1000);
        }

        return null;
    }

    /// <summary>A question for the address of the router's, which it answers.</summary>
    private static byte[] Question(WifiRig rig)
    {
        ModelRouter router = rig.Chip.Firmware.Router;
        return
        [
            0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, .. rig.Wifi.Address, 0x08, 0x06,
            0, 1, 0x08, 0, 6, 4, 0, 1, .. rig.Wifi.Address, 192, 168, 77, 20, 0, 0, 0, 0, 0, 0, .. router.OwnAddress
        ];
    }

    private static void OpenNetworks()
    {
        Check.Case("An open network");
        WifiRig rig = JoinChecks.Joined(null, out string? failure, Named("Open Cafe", string.Empty));
        BcmStation station = rig.Wifi.Station!;
        WifiFirmwareModel firmware = rig.Chip.Firmware;
        Check.Null(failure, "it is joined with no passphrase");
        Check.That(station.IsOn && station.JoinTarget!.Address[5] == 0x01 && firmware.JoinedTo!.Address[5] == 0x01, "the firmware is on its access point");
        Check.That(firmware.KeyManagement == 0 && firmware.Ciphers == 0 && firmware.KeysGiven.Count == 0 && station.Handshake is null && station.KeyMessagesSent == 0, "no key is managed, asked for or given");
        Check.Equal(0, Program.Count(rig, "key: the network's key"), "and none is worked out");
        List<byte[]> handed = [];
        Check.That(station.Send(Question(rig)) && Serve(rig, handed) is null && handed.Count == 1, "packets go both ways");
        rig.CheckClean();

        Check.Case("An open network after one with a passphrase, and back");
        rig = JoinChecks.Joined(null, out failure);
        JoinChecks.CheckOn(rig, failure, 0x58, "the watch is on the bench's network");
        Check.Null(rig.Wifi.Join(Named("Open Cafe", string.Empty)), "then on the open one: the model checked that nothing of the first one's security was left");
        Check.Null(rig.Wifi.Join(Named("Bench-Home")), "then on the first again");
        JoinChecks.CheckOn(rig, null, 0x58, "with its keys");
        rig.CheckClean();

        Check.Case("A name that asks for less, or for more, than what is known of it");
        rig = JoinChecks.Joined(null, out failure, Named("Bench-Home", string.Empty));
        Check.Fails(failure, "the network to join is wpa2, and was known as open", "one known as open is not joined once it asks for a passphrase");
        rig = JoinChecks.Joined(null, out failure, Named("Open Cafe"));
        Check.Fails(failure, "the network to join is open, which is not joined yet", "one known with a passphrase is not joined when it asks for none: it is somebody else's");
        Check.Equal(0, rig.Chip.Firmware.JoinsAsked, "and the firmware is asked nothing");
    }

    private static void LeavesAndTakesAnother()
    {
        Check.Case("A network that is left");
        WifiRig rig = JoinChecks.Joined(null, out string? failure);
        BcmStation station = rig.Wifi.Station!;
        WifiFirmwareModel firmware = rig.Chip.Firmware;
        Check.Null(failure, "the watch is on the network");
        rig.Wifi.Leave();
        Check.That(!station.IsOn && !station.CanSend && station.JoinTarget is null && station.JoinFailure is null && rig.Wifi.JoinFailure is null, "the station is on none, and nothing failed");
        Check.That(firmware.JoinedTo is null && firmware.Leaves == 1, "the firmware left its access point, once");
        rig.Wifi.Leave();
        Check.Equal(1, firmware.Leaves, "left again, nothing is asked of it");
        Check.Fails(rig.Wifi.Serve(_ => { }), "on no network", "there is nothing to serve");
        Check.Null(rig.Wifi.LookAgain(null, null), "it looks around still");
        Check.Equal(15, station.Networks.Count, "and hears the same networks");
        Check.Null(rig.Wifi.Join(Named("Both")), "another network is joined");
        JoinChecks.CheckOn(rig, null, 0x05, "with its keys");
        rig.CheckClean();

        Check.Case("A network whose end is said late, once another is being joined");
        rig = JoinChecks.Joined(r => r.Chip.Firmware.ReadsBeforeLeaveIsSaid = 60, out failure);
        Check.Null(failure, "the watch is on the network");
        rig.Wifi.Leave();
        Check.Null(rig.Wifi.Join(Named("Both")), "what is said of the first does not end the join of the second");
        JoinChecks.CheckOn(rig, null, 0x05, "which has its keys");
        rig.CheckClean();

        Check.Case("A passphrase that was mistyped, then typed right");
        rig = JoinChecks.Joined(null, out failure, Named("Bench-Home", "a bench passphrasE"));
        station = rig.Wifi.Station!;
        Check.That(failure is not null && station.PassphraseRefused, "the first is known to be what was refused");
        Check.Null(rig.Wifi.Join(Named("Bench-Home")), "the second is taken");
        Check.That(!station.PassphraseRefused, "and nothing is held against it");
        rig.CheckClean();
        rig = JoinChecks.Joined(null, out failure, Named("Bench-Home", "a bench passphrasE"));
        rig.Wifi.Leave();
        Check.That(failure is not null && rig.Wifi.JoinFailure is null, "once the station is told to be on none, why it did not join is no longer said");
        rig = JoinChecks.Joined(null, out failure, Named("Bench-Home", "a bench passphrasE"));
        Check.Fails(rig.Wifi.Join(Named("Nowhere")), "the network to join was not heard", "another that is out of reach is not joined");
        Check.That(!rig.Wifi.Station!.PassphraseRefused, "and its passphrase is not what is blamed");
        rig = JoinChecks.Joined(r => r.Chip.Firmware.AccessPointIsSilent = true, out failure);
        Check.That(failure is not null && !rig.Wifi.Station!.PassphraseRefused, "an access point that does not answer says nothing of the passphrase");
        rig = JoinChecks.Joined(null, out failure, WifiKnownNetwork.WithKey(Encoding.ASCII.GetBytes("Bench-Home"), Named("Bench-Home").Key()));
        JoinChecks.CheckOn(rig, failure, 0x58, "a network known by its key is joined with it");
    }

    private static void LooksAroundOnANetwork()
    {
        Check.Case("A look around while on a network");
        WifiRig rig = JoinChecks.Joined(null, out string? failure);
        BcmStation station = rig.Wifi.Station!;
        WifiFirmwareModel firmware = rig.Chip.Firmware;
        Check.Null(failure, "the watch is on the network");
        firmware.Air.RemoveAt(1);
        firmware.SendsOtherThings = true;
        List<WifiNetwork> before = station.Networks;
        List<byte[]> handed = [];
        int sent = 0;
        string? looked = rig.Wifi.LookAgain(packet => handed.Add(packet.ToArray()), () => sent += sent < 3 && station.Send(Question(rig)) ? 1 : 0);
        Check.Null(looked, "the look ends");
        Check.That(station.IsOn && firmware.JoinedTo is not null && firmware.KeysAreRight, "the station is on its network still, with its keys");
        Check.That(station.Networks.Count == 14 && before.Count == 15, $"what it heard is another list, without the network that went: {station.Networks.Count}, {before.Count}");
        int answers = 0;
        foreach (byte[] packet in handed)
        {
            answers += packet.AsSpan(0, 6).SequenceEqual(rig.Wifi.Address) && packet[12] == 0x08 && packet[13] == 0x06 && packet[21] == 2 ? 1 : 0;
        }

        Check.That(sent == 3 && answers == 3 && handed.Count > 10, $"packets went both ways meanwhile, the network's own among them: {sent} sent, {answers} answered, {handed.Count} received");
        firmware.SendsOtherThings = false;
        handed.Clear();
        Check.That(station.Send(Question(rig)) && Serve(rig, handed) is null && handed.Count == 1, "and after");
        rig.CheckClean();

        Check.Case("A broadcast key that changes during a look around");
        firmware.AccessPoint.GroupKey[0] ^= 0x5A;
        firmware.AccessPoint.GroupIndex = 2;
        byte[] change = firmware.AccessPoint.GroupMessage();
        bool changed = false;
        Check.Null(
            rig.Wifi.LookAgain(
                _ => { },
                () =>
                {
                    if (!changed)
                    {
                        changed = true;
                        firmware.ChangeBroadcastKey(change);
                    }
                }),
            "the look ends");
        Check.That(firmware.AccessPoint.GroupAnswers == 1 && firmware.KeysGiven.Count == 3 && station.IsOn, "the key is taken and answered before it is over");
        rig.CheckClean();

        Check.Case("An access point that lets the station go during a look around");
        bool gone = false;
        Check.Null(
            rig.Wifi.LookAgain(
                _ => { },
                () =>
                {
                    if (!gone)
                    {
                        gone = true;
                        firmware.LetGo();
                    }
                }),
            "the look ends");
        Check.Fails(Serve(rig, handed), "let the station go (reason 2)", "the end is seen at the next pass over the network");
        Check.That(!station.IsOn && station.JoinStep == WifiJoinStep.Left, "the station is on none");
    }

    private static void ListOfNetworks()
    {
        Check.Case("The list a user chooses in");
        WifiRig rig = WifiRig.Found();
        Check.Null(rig.Wifi.StartFirmware(WifiRig.Firmware()), "the firmware runs");
        Check.Null(rig.Wifi.LookForNetworks(), "the scan ends");
        List<WifiNetwork> heard = rig.Wifi.Station!.Networks;
        WifiChoices choices = new();
        List<WifiChoice> list = choices.Of(heard, null, _ => false);
        Check.Equal(
            "Bench-Home -48 Password, New-WPA3 -55 Other, Both -66 Password, Six -68 Other, Open Cafe -70 Open, Office -77 Other, Office-Guest -78 Open, Hotel -79 Other, Old-WPA -80 Other, Caf\u00e9 du -82 Other, Short element -84 Other",
            Text(list),
            "each name once, by its nearest access point; the two that hide theirs are not there");

        List<WifiChoice> again = choices.Of(heard, null, name => Encoding.UTF8.GetString(name) is "Office-Guest" or "Both");
        Check.That(Text(again).StartsWith("Both -66 Password, Office-Guest -78 Open, Bench-Home -48", StringComparison.Ordinal) && again[0].IsKnown && again[1].IsKnown && !again[2].IsKnown, "the ones the device knows come first");
        Check.That(again[0].Id == list[2].Id && again[2].Id == list[0].Id, "and each keeps its number");
        Check.That(Encoding.UTF8.GetString(choices.NameOf(list[2].Id)!) == "Both" && choices.NameOf(0) is null && choices.NameOf(99) is null && choices.NameOf(-1) is null, "a number gives its name back, and one that is none gives none");

        WifiNetwork away = new(Encoding.ASCII.GetBytes("Away"), [2, 0, 0, 0, 0, 1], 0x1000 | 6, 0, -90, 0x11, ModelNetwork.Newer(ModelNetwork.Passphrase));
        again = choices.Of(heard, away, _ => false);
        Check.That(Text(again).StartsWith("Away -90 Password, Bench-Home", StringComparison.Ordinal) && again.Count == list.Count + 1, "the one it is on is first, though the look did not hear it");
        again = choices.Of(heard, heard[3], _ => false);
        Check.That(again.Count == list.Count && again[0].Id == list[2].Id, "and is there once when it did");

        // The same name, from an access point that asks for nothing and is heard better.
        List<WifiNetwork> two =
        [
            new(Encoding.ASCII.GetBytes("Twice"), [2, 0, 0, 0, 0, 2], 0x1000 | 6, 0, -30, 0x01, []),
            new(Encoding.ASCII.GetBytes("Twice"), [2, 0, 0, 0, 0, 3], 0x1000 | 6, 0, -60, 0x11, ModelNetwork.Newer(ModelNetwork.Passphrase))
        ];
        Check.Equal("Twice -30 Password", Text(choices.Of(two, null, _ => false)), "a name said open by one access point and not by another asks for its password");
        Check.Equal(0, choices.Of([], null, _ => false).Count, "nothing heard, nothing to choose");
    }

    private static string Text(List<WifiChoice> list)
    {
        List<string> parts = [];
        foreach (WifiChoice choice in list)
        {
            parts.Add($"{WifiNetwork.Readable(choice.NameBytes)} {choice.Signal} {choice.Access}");
        }

        return string.Join(", ", parts);
    }

    private static void Names()
    {
        Check.Case("Names as a screen writes them");
        Check.Equal("Livebox-1A2B", WifiNetwork.Readable(Encoding.ASCII.GetBytes("Livebox-1A2B")), "plain letters");
        Check.Equal("Caf\u00e9 d'\u00e9t\u00e9", WifiNetwork.Readable(Encoding.UTF8.GetBytes("Caf\u00e9 d'\u00e9t\u00e9")), "UTF-8");
        Check.Equal("Caf? du", WifiNetwork.Readable([(byte)'C', (byte)'a', (byte)'f', 0xE9, (byte)' ', (byte)'d', (byte)'u']), "bytes that are none");
        Check.Equal("a?b", WifiNetwork.Readable([(byte)'a', (byte)'\n', (byte)'b']), "a line's end does not end the line");
        Check.That(WifiNetwork.Readable([]).Length == 0 && WifiNetwork.Readable(new byte[6]).Length == 0, "a hidden name is empty");
    }

    private static void KeysAreNoApps()
    {
        Check.Case("The file of the keys, which no app is given");
        ReservedFile keys = new(WifiBook.FilePath);
        foreach (string path in (string[])["/System/WiFi.txt", "/system/wifi.TXT", "/SYSTEM~1/WIFI~1.TXT", "/System/WIFI~12.TXT", "/SYSTE~10/WiFi.txt", "/System/WiFi.txt.", "/System /WiFi.txt"])
        {
            Check.That(keys.Is(path), $"{path} is it");
        }

        foreach (string path in (string[])["/", "/System", "/WiFi.txt", "/System/Settings.txt", "/System/WiFi.txt/more", "/Documents/WiFi.txt", "/Documents/System/WiFi.txt", "/System/WiFi", "/System/~1", "/System/Notes~1.txt"])
        {
            Check.That(!keys.Is(path), $"{path} is not");
        }

        Check.That(keys.IsMovedBy("/System", "Mine") && keys.IsMovedBy("/SYSTEM~1", "Mine") && keys.IsMovedBy("/System/WiFi.txt", "Notes.txt"), "neither it nor its folder takes another name");
        Check.That(keys.IsMovedBy("/Mine", "system") && keys.IsMovedBy("/System/Notes.txt", "wifi.txt"), "and nothing takes theirs");
        Check.That(!keys.IsMovedBy("/Documents", "Papers") && !keys.IsMovedBy("/System/Notes.txt", "Other.txt") && !keys.IsMovedBy("/Documents/a", "System"), "the rest is renamed as before");
    }

    private static void KnownNetworks()
    {
        Check.Case("The networks the device knows");
        MemoryStore store = new();
        WifiBook book = new(store);
        Check.That(book.Load() == 0 && book.Networks.Count == 0 && !store.TryStat(WifiBook.FilePath, out _), "none at first, and reading them writes nothing");
        WifiKnownNetwork home = Named("Caf\u00e9\nd'\u00e9t\u00e9 = #1", "un mot de passe");
        Check.That(book.Add(home) && book.Add(Named("Open", string.Empty)), "one with a passphrase and an open one are kept");
        Check.That(store.ReadFile(WifiBook.FilePath, 4096, out byte[] bytes) == FileResult.Done, "in the system's file");
        string text = Encoding.UTF8.GetString(bytes);
        Check.That(!text.Contains("mot de passe", StringComparison.Ordinal) && !text.Contains(Convert.ToHexString(Encoding.UTF8.GetBytes("un mot de passe")), StringComparison.OrdinalIgnoreCase), "which holds no passphrase, in letters or in hexadecimal");

        WifiBook read = new(store);
        Check.That(read.Load() == 0 && read.Networks.Count == 2, "another start reads them back");
        Check.That(read.Find(home.Name) is WifiKnownNetwork found && !found.IsOpen && found.Passphrase.Length == 0 && found.Key().AsSpan().SequenceEqual(WpaKeys.Master(home.Passphrase, home.Name)), "the first by the key its passphrase gives");
        Check.That(read.Find("Open"u8) is { IsOpen: true } && read.Find("open"u8) is null, "the second open, by its exact name");
        Check.That(read.Add(Named("Open", "now it has one")) && read.Networks.Count == 2 && read.Find("Open"u8) is { IsOpen: false }, "a network whose passphrase changed takes its own place");
        Check.That(read.Remove(home.Name) && read.Remove(home.Name) && read.Networks.Count == 1 && book.Load() == 0 && book.Networks.Count == 1, "one that is forgotten is no longer there at the next start");

        Check.Case("A file of networks that somebody wrote");
        string key = new('A', 64);
        string[] lines = ["# a comment", "", "4869 " + key, "4869 open", "zz open", "48 " + key[..63], "48 " + key[..62], "486 open", " open", "48", new string('4', 66) + " open", "4a4B Open", "4a4B open\r"];
        store.WriteFile(WifiBook.FilePath, Encoding.UTF8.GetBytes(string.Join('\n', lines)));
        Check.Equal(9, book.Load(), "the lines that name no network, or one named already, are passed over");
        Check.That(book.Networks.Count == 2 && book.Find("Hi"u8) is { IsOpen: false } && book.Find("JK"u8) is { IsOpen: true }, "the others are read");
        store.WriteFile(WifiBook.FilePath, new byte[9000]);
        Check.That(book.Load() == 0 && book.Networks.Count == 0, "a file larger than one can be is not");

        Check.Case("More networks than the device knows");
        for (int i = 0; i <= WifiBook.Most; i++)
        {
            book.Add(WifiKnownNetwork.WithKey(Encoding.ASCII.GetBytes($"A network of thirty-two bytes {i:D2}"), WifiRig.Bytes(WpaKeys.MasterLength, (uint)i + 1)));
        }

        Check.That(book.Networks.Count == WifiBook.Most && book.Find("A network of thirty-two bytes 00"u8) is null && book.Find("A network of thirty-two bytes 32"u8) is not null, "the one it has known the longest goes");
        Check.That(read.Load() == 0 && read.Networks.Count == WifiBook.Most, "and as many are read back: the file is not larger than the kernel reads");
    }
}
