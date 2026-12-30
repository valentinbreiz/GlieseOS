using System;
using GlieseOS.Settings;

namespace GlieseOS.Tests;

/// <summary>What the watch takes for an address typed by hand, and what it refuses.</summary>
internal static class AddressChecks
{
    private const string Mask = AddressSettings.UsualMask;

    public static void Run()
    {
        Check.Case("Addresses as people write them");
        Reads("0.0.0.0", 0);
        Reads("192.168.1.42", 0xC0A8012A);
        Reads("255.255.255.255", 0xFFFFFFFF);
        Reads("010.001.000.009", 0x0A010009);
        string[] wrong = ["", ".", "1", "1.2.3", "1.2.3.", ".1.2.3", "1..2.3", "1.2.3.4.", "1.2.3.4.5", "256.1.1.1", "1.1.1.256", "1.1.1.0001", "1.2.3.4 ", " 1.2.3.4", "1,2.3.4", "-1.2.3.4", "1.2.3.x", "fe80::1"];
        foreach (string text in wrong)
        {
            Check.That(!AddressSettings.TryParse(text, out _), $"'{text}' is no address");
        }

        Check.Case("Addresses the watch takes by hand");
        Takes(true, "192.168.1.42", Mask, "192.168.1.1", "192.168.1.1", "a home network's");
        Takes(true, "10.0.0.9", "255.0.0.0", "", "", "with no gateway and no DNS server");
        Takes(true, "223.255.255.1", "255.255.255.252", "1.1.1.1", "8.8.8.8", "the last addresses that name one machine");
        Takes(false, "", Mask, "", "", "no address");
        Takes(false, "192.168.1.42", "", "", "", "no mask");
        Takes(false, "192.168.1", Mask, "", "", "an address cut short");
        Takes(false, "192.168.1.42", Mask, "192.168.1", "", "a gateway cut short");
        Takes(false, "192.168.1.42", Mask, "", "1.1.1", "a DNS server cut short");
        foreach (string nobody in (string[])["0.0.0.0", "0.1.2.3", "127.0.0.1", "224.0.0.1", "255.255.255.255"])
        {
            Takes(false, nobody, Mask, "", "", $"{nobody}, which names no machine of a network");
            Takes(false, "192.168.1.42", Mask, nobody, "", $"{nobody} as a gateway");
            Takes(false, "192.168.1.42", Mask, "", nobody, $"{nobody} as a DNS server");
        }

        Check.Case("Masks");
        bool each = true;
        for (int ones = 1; ones <= 32; ones++)
        {
            uint mask = uint.MaxValue << (32 - ones);
            string text = $"{mask >> 24}.{(mask >> 16) & 0xFF}.{(mask >> 8) & 0xFF}.{mask & 0xFF}";
            each &= AddressSettings.IsValidManual("192.168.1.42", text, "", "");
        }

        Check.That(each, "each of the 32 masks is taken");
        foreach (string mask in (string[])["0.0.0.0", "255.0.255.0", "255.255.255.1", "0.255.255.255", "192.168.1.1", "255.255.255"])
        {
            Takes(false, "192.168.1.42", mask, "", "", $"{mask} as a mask");
        }

        Check.That(AddressSettings.Default.Automatic && AddressSettings.Default.Address.Length == 0, "a watch nobody set asks a server, and has no address of its own");
    }

    private static void Reads(string text, uint expected)
    {
        Check.That(AddressSettings.TryParse(text, out uint value) && value == expected, $"'{text}' is {expected:X8}");
    }

    private static void Takes(bool taken, string address, string mask, string gateway, string server, string what)
    {
        Check.That(AddressSettings.IsValidManual(address, mask, gateway, server) == taken, $"{(taken ? "taken" : "refused")}: {what}");
    }
}
