using System;
using System.Collections.Generic;
using System.Text;
using GlieseOS.Drivers.Bluetooth.Link;

namespace GlieseOS.Tests;

/// <summary>What the watch answers a phone that reads and writes its attributes, the requests no phone makes among them.</summary>
internal static class AttributeChecks
{
    public static void Run()
    {
        Requests();
        Lines();
        Anything();
    }

    private static void Requests()
    {
        Check.Case("Requests about the attributes, and their answers");
        PhoneService service = new("Espruino Gliese");

        // The table: 1 to 5 the name and the kind, 6 the attributes', 7 to 12 the line.
        (string What, bool Trusted, string Request, string Answer)[] cases =
        [
            ("the services with short numbers", false, "10 0100 FFFF 0028", "11 06 0100 0500 0018 0600 0600 0118"),
            ("then the one with a long one", false, "10 0700 FFFF 0028", "11 14 0700 0C00 9ECADC240EE5A9E093F3A3B50100406E"),
            ("and no more", false, "10 0D00 FFFF 0028", "01 10 0D00 0A"),
            ("groups of another kind", false, "10 0100 FFFF 0328", "01 10 0100 10"),
            ("a range that starts at 0", false, "10 0000 FFFF 0028", "01 10 0000 01"),
            ("a range that ends before it starts", false, "08 0500 0400 0328", "01 08 0500 01"),
            ("the line's service by its number", false, "06 0100 FFFF 0028 9ECADC240EE5A9E093F3A3B50100406E", "07 0700 0C00"),
            ("a service that is not there", false, "06 0100 FFFF 0028 0F18", "01 06 0100 0A"),
            ("the first characteristics", false, "08 0100 0500 0328", "09 07 0200 02 0300 002A 0400 02 0500 012A"),
            ("the name, by its kind", false, "08 0100 FFFF 002A", "09 11 0300 " + Hex("Espruino Gliese")),
            ("what tells if the attributes changed, which is not there", false, "08 0100 FFFF 2A2B", "01 08 0100 0A"),
            ("how to be told, by its kind", false, "08 0800 FFFF 0229", "01 08 0C00 05"),
            ("the same on a link to trust", true, "08 0800 FFFF 0229", "09 04 0C00 0000"),
            ("what the last attributes are", false, "04 0B00 0C00", "05 02 0B00 9ECADC240EE5A9E093F3A3B50300406E"),
            ("and the very last", false, "04 0C00 FFFF", "05 01 0C00 0229"),
            ("the name", false, "0A 0300", "0B " + Hex("Espruino Gliese")),
            ("the name from its 9th letter", false, "0C 0300 0900", "0D " + Hex("Gliese")),
            ("the name from its end", false, "0C 0300 0F00", "0D"),
            ("the name past its end", false, "0C 0300 1000", "01 0C 0300 07"),
            ("an attribute that is not there", false, "0A 0D00", "01 0A 0D00 01"),
            ("attribute 0", false, "0A 0000", "01 0A 0000 01"),
            ("the end the phone writes to", true, "0A 0900", "01 0A 0900 02"),
            ("the end it is told at", true, "0A 0B00", "01 0A 0B00 02"),
            ("a write to the name", true, "12 0300 41", "01 12 0300 03"),
            ("a write to the line", false, "12 0900 41", "01 12 0900 05"),
            ("the same on a link to trust", true, "12 0900 41", "13"),
            ("to be told", false, "12 0C00 0100", "01 12 0C00 05"),
            ("to be told, in one byte", true, "12 0C00 01", "01 12 0C00 0D"),
            ("a write in several parts", true, "16 0900 0000 41", "01 16 0000 06"),
            ("several reads at once", false, "0E 0300 0500", "01 0E 0000 06"),
            ("a request nobody knows", false, "3F", "01 3F 0000 06"),
            ("a command nobody knows", false, "7F", ""),
            ("a signed write", true, "D2 0900 41 000000000000000000000000", ""),
            ("a write with no attribute", true, "52 09", ""),
            ("a read with half an attribute", false, "0A 03", "01 0A 0000 04"),
            ("a range with a kind of 3 bytes", false, "08 0100 FFFF 002A00", "01 08 0100 04"),
            ("nothing", false, "", ""),
        ];
        byte[] room = new byte[LinkPackets.Longest];
        foreach ((string what, bool trusted, string request, string answer) in cases)
        {
            int length = service.Server.Answer(Bytes(request), trusted, room);
            Check.Equal(answer.Replace(" ", string.Empty), Convert.ToHexString(room, 0, length), what);
        }

        Check.That(!service.IsHeard, "none of them has the watch speak");
        service.Server.Answer(Bytes("12 0C00 0100"), true, room);
        Check.That(service.IsHeard, "one phone to be trusted asks for it, and does");
        int agreed = service.Server.Answer(Bytes("02 8300"), true, room);
        Check.Equal("03F700", Convert.ToHexString(room, 0, agreed), "the watch says how long its messages can be");
        Check.Equal(128, service.Server.LongestValue, "and keeps to the phone's");
        service.Server.Answer(Bytes("02 0500"), true, room);
        Check.Equal(20, service.Server.LongestValue, "but no phone is under 23");
        service.Server.Answer(Bytes("02 FFFF"), true, room);
        Check.Equal(244, service.Server.LongestValue, "nor over the watch");
        agreed = service.Server.Answer(Bytes("10 0100 FFFF 0028"), true, room);
        Check.Equal("1106010005000018060006000118", Convert.ToHexString(room, 0, agreed), "an answer has services of one length, whatever its room");
        service.Forget();
        Check.That(!service.IsHeard && service.Server.LongestValue == 20, "none of it holds for the next phone");
    }

    private static void Lines()
    {
        Check.Case("The lines a phone writes");
        PhoneService service = new("Espruino Gliese");
        List<string> lines = [];
        service.LineCame = line => lines.Add(Encoding.Latin1.GetString(line));
        Write(service, "one\ntw");
        Write(service, "o\n\n");
        Check.Equal("one|two|", string.Join('|', lines), "come one at a time, however they were cut");

        lines.Clear();
        string longest = new('a', PhoneService.LongestLine);
        Write(service, longest + "\n" + longest + "b\nafter\n");
        Check.That(lines.Count == 2 && lines[0] == longest && lines[1] == "after", "one that is too long is left out, and the next is not");
        Check.Equal(1, service.TooLong, "it is counted");

        lines.Clear();
        Write(service, "half");
        service.Forget();
        Write(service, "whole\n");
        Check.Equal("whole", string.Join('|', lines), "one a phone left halfway does not start the next phone's");
    }

    /// <summary>Requests drawn at random: nothing is thrown, no answer is longer than agreed, and nothing is written without trust.</summary>
    private static void Anything()
    {
        Check.Case("Half a million requests drawn at random");
        PhoneService service = new("Espruino Gliese");
        Random random = new(1575479849);
        byte[] room = new byte[LinkPackets.Longest];
        byte[] numbers = [0x02, 0x04, 0x06, 0x08, 0x0A, 0x0C, 0x0E, 0x10, 0x12, 0x16, 0x18, 0x1E, 0x52, 0xD2];
        int tooLong = 0;
        int wrong = 0;
        for (int i = 0; i < 500000; i++)
        {
            byte[] request = new byte[random.Next(0, 24)];
            random.NextBytes(request);
            if (request.Length != 0 && random.Next(8) != 0)
            {
                request[0] = numbers[random.Next(numbers.Length)];
            }

            // Mostly attributes that are there, or nearly.
            for (int at = 1; at + 1 < Math.Min(request.Length, 5) && random.Next(4) != 0; at += 2)
            {
                request[at] = (byte)random.Next(0, 15);
                request[at + 1] = 0;
            }

            int length = service.Server.Answer(request, false, room);
            tooLong += length > service.Server.MessageLength ? 1 : 0;
            bool isAnswer = length == 0 || (room[0] == 1 && length == 5 && room[1] == request[0]) || room[0] == request[0] + 1;
            wrong += isAnswer ? 0 : 1;
        }

        Check.Equal(0, tooLong, "no answer is too long");
        Check.Equal(0, wrong, "each is one to its request");
        Check.That(service.Bytes == 0 && !service.IsHeard, "and a phone that was not paired wrote nothing");
    }

    private static void Write(PhoneService service, string text)
    {
        byte[] room = new byte[LinkPackets.Longest];
        byte[] bytes = Encoding.Latin1.GetBytes(text);
        for (int at = 0; at < bytes.Length; at += 20)
        {
            service.Server.Answer([0x52, 0x09, 0x00, .. bytes.AsSpan(at, Math.Min(20, bytes.Length - at))], true, room);
        }
    }

    private static byte[] Bytes(string digits)
    {
        return Convert.FromHexString(digits.Replace(" ", string.Empty));
    }

    private static string Hex(string text)
    {
        return Convert.ToHexString(Encoding.ASCII.GetBytes(text));
    }
}
