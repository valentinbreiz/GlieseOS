using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using GlieseOS.Drivers.Bluetooth;
using GlieseOS.Drivers.Bluetooth.Link;
using GlieseOS.Notifications;

namespace GlieseOS.Tests;

/// <summary>The phone's notifications: the lines it writes for them, the book that keeps them, and what the phone is told.</summary>
internal static class NotificationChecks
{
    public static void Run()
    {
        Lines();
        Words();
        Texts();
        Refused();
        AnyBytes();
        Book();
        OverALink();
    }

    private static void Lines()
    {
        Check.Case("The lines of a notification");
        Same("""{"t":"notify","id":7,"src":"Messages","title":"Alice","body":"Hello"}""", "7|Messages|Alice|Hello", "one from an app");
        Same("""{"t":"notify","id":-1575479849,"src":"Chat","title":"Bob","subject":"Lunch","body":"At noon?","sender":"Bob"}""", "-1575479849|Chat|Bob|Lunch\nAt noon?", "what it is about goes over its text");
        Same("""{"t":"notify","id":8,"src":"SMS Message","body":"Hi","sender":"Carol","tel":"+33123"}""", "8|SMS Message|Carol|Hi", "with no title, who wrote is the title");
        Same("""{"t":"notify","id":8,"src":"SMS Message","body":"Hi","tel":"+33123"}""", "8|SMS Message|+33123|Hi", "or the number");
        Same("""{"t":"notify","id":8,"src":"Mail","subject":"Lunch"}""", "8|Mail|Lunch|", "or what it is about, once");
        Same("""{"t":"notify","id":8,"src":"Mail","title":"Dan","subject":"Lunch"}""", "8|Mail|Dan|Lunch", "a subject alone is the text");
        Same("""{"t":"notify","id":8,"src":"Mail","title":"Lunch","subject":"Lunch","body":"x"}""", "8|Mail|Lunch|x", "a subject that is the title is not said again");
        Same("""{"t":"notify","id":8,"src":"Player"}""", "8|Player|Player|", "with nothing else, the app is the title");
        Same("""{"t":"notify","id":8}""", "8|Phone|Phone|", "and with no app, the phone");
        Same("""{"t":"notify","id":8,"src":null,"title":"A","body":null}""", "8|Phone|A|", "null is nothing");
        Same("""{"t":"notify","id":9,"src":"Chat","title":"A","body":"B","reply":true,"actions":[{"title":"Mark as read"},{"title":"Mute","x":[1,2,{}]}]}""", "9|Chat|A|B", "its actions are passed over, and their titles are not its own");
        Same("""{ "t" : "notify" , "id" : 9 , "src" : "Chat" , "title" : 'It"s' , body : "B" }""", "9|Chat|It\"s|B", "spaces, the other quotes and names with none");
        Same($$"""{"t":"notify","id":9,"a":{{Nested("{\"a\":", "}", 7)}},"b":{{Nested("[", "]", 7)}}}""", "9|Phone|Phone|", "objects and lists, seven deep");

        (NotificationBook book, PhoneFeed feed) = Make();
        feed.Take("GB({\"t\":\"notify\",\"id\":1,\"src\":\"Chat\",\"title\":\"A\"})"u8);
        Check.Equal(1, book.All().Length, "the byte in front can be missing");
        feed.Take("\u0010GB({\"t\":\"notify-\",\"id\":1})"u8);
        Check.That(book.All().Length == 0 && book.TakenBack == 1, "one the phone does not have any more goes");
        feed.Take("\u0010GB({\"t\":\"notify-\",\"id\":1})"u8);
        Check.That(book.TakenBack == 1 && feed.Unreadable == 0, "once");
        foreach (string other in new[] { "\u0010setTime(1798682604);E.setTimeZone(1.0);", "\u0010GB({\"t\":\"is_gps_active\"})", "\u0010GB({\"t\":\"call\",\"cmd\":\"incoming\",\"name\":\"A\",\"number\":\"1\"})", string.Empty, "\u0010", "G", "hello" })
        {
            feed.Take(Encoding.Latin1.GetBytes(other));
        }

        Check.That(book.Came == 1 && feed.Unreadable == 0, "every other line is passed over");
    }

    private static void Words()
    {
        Check.Case("The ways a character is written");
        Same("""{"t":"notify","id":1,"src":"C","title":"\xe9t\xe9 \u20ac5","body":"a\nb\tc"}""", "1|C|\u00e9t\u00e9 \u20ac5|a\nb c", "by its number, in two digits or four");
        Same("{\"t\":\"notify\",\"id\":1,\"src\":\"C\",\"title\":\"\u00a9 \u00b5\"}", "1|C|\u00a9 \u00b5|", "as a byte");
        Same("""{"t":"notify","id":1,"src":"C","title":"\"q\" \\ \/ \'"}""", "1|C|\"q\" \\ / '|", "after a stroke");
        Same("""{"t":"notify","id":1,"src":"C","title":"a\7b\x07c\0d\v\f\b\r\20e"}""", "1|C|abcde|", "what is no character to show goes");
        Same("""{"t":"notify","id":1,"src":"C","title":"\101\60\1012\400"}""", "1|C|A0A2 0|", "in eights, as far as a byte goes");
        Same("""{"t":"notify","id":1,"src":"C","title":atob("4unq6A=="),"body":atob('4OI=')}""", "1|C|\u00e2\u00e9\u00ea\u00e8|\u00e0\u00e2", "in base 64");
        Same("""{"t":"notify","id":1,"src":"C","title":atob("")}""", "1|C|C|", "which can be nothing");
    }

    private static void Texts()
    {
        Check.Case("What a watch can show of a text");
        Check.Equal("a b", PlainText.Of("  a \t\r\n  b\n ", 100), "one space between two words");
        Check.Equal("a\nb c", PlainText.Of("  a \t\r\n \n  b  c\n ", 100, keepsLines: true), "or one line break");
        Check.Equal("a b", PlainText.Of("a\u00a0\u202f\u2009b", 100), "every kind of space is one");
        Check.Equal("ab", PlainText.Of("\ufeff\u200ea\u00ad\u200d\ufe0f\u202eb\u2069", 100), "what has no shape goes");
        Check.Equal("a\nb", PlainText.Of("a\u2028b", 100, keepsLines: true), "the other line break is one");
        Check.Equal("ok \ufffd \ufffd", PlainText.Of("ok \ud83d\udc4d\ud83c\udffd \ud83d", 100), "a picture is a mark, and so is half of one");
        Check.Equal("abc", PlainText.Of("abc", 3), "a text of the most there can be is whole");
        Check.Equal("ab\u2026", PlainText.Of("abcd", 3), "a longer one is cut");
        Check.Equal("a\u2026", PlainText.Of("a bcd", 3), "with no space before the cut");
        Check.Equal(string.Empty, PlainText.Of(null, 3), "nothing is an empty text");
        Check.Equal("8|C|C|" + new string('x', 599) + "\u2026", Read($$"""{"t":"notify","id":8,"src":"C","body":"{{new string('x', 3000)}}"}"""), "a notification keeps 600 characters");
    }

    private static void Refused()
    {
        Check.Case("Lines that are not whole, or not what the app writes");
        foreach (string wrong in new[]
        {
            "", "{", "{}", "[]", "1", "{\"t\":\"notify\",\"id\":1", "{\"t\":\"notify\",\"id\":1,}", "{\"t\":\"notify\" \"id\":1}", "{\"t\":\"notify\",\"id\":1}}", "{\"t\":\"notify\",\"id\":1};",
            "{\"t\":\"notify\",\"id\":\"x\"}", "{\"t\":\"notify\"}", "{\"t\":\"notify\",\"id\":99999999999}", "{\"t\":\"notify\",\"id\":1.5}", "{\"t\":\"notify\",\"id\":1,\"title\":\"a}",
            "{\"t\":\"notify\",\"id\":1,\"title\":\"a\\", "{\"t\":\"notify\",\"id\":1,\"title\":\"\\xg0\"}", "{\"t\":\"notify\",\"id\":1,\"title\":\"\\u12\"}", "{\"t\":\"notify\",\"id\":1,\"title\":\"\\x",
            "{\"t\":\"notify\",\"id\":1,\"title\":atob(\"4\")}", "{\"t\":\"notify\",\"id\":1,\"title\":atob(\"4unq6A==\"}", "{\"t\":\"notify\",\"id\":1,\"title\":atob(4)}", "{\"t\":\"notify\",\"id\":1,\"title\":atob}",
            "{\"t\":\"notify\",\"id\":1,\"title\":reset()}", "{\"t\":\"notify\",\"id\":1,\"a\":[1,2}", "{\"t\":\"notify\",\"id\":1,\"a\":]}",
            "{\"t\":\"notify\",\"id\":1,\"a\":}", "{\"t\":\"notify\",\"id\":1,\"title\":\"\\x}",
            "{\"t\":\"notify\",\"id\":1,\"a\":" + Nested("{\"a\":", "}", 8) + "}", "{\"t\":\"notify\",\"id\":1,\"a\":" + Nested("[", "]", 8) + "}",
            "{\"t\":\"notify\",\"id\":1,\"a\":" + new string('[', 3000), "{\"t\":\"notify\",\"id\":1,\"a\":" + string.Concat(Enumerable.Repeat("{\"a\":", 700)),
        })
        {
            (NotificationBook book, PhoneFeed feed) = Make();
            feed.Take(Encoding.Latin1.GetBytes("\u0010GB(" + wrong + (wrong.EndsWith('\\') || wrong.EndsWith('x') ? string.Empty : ")")));
            bool isOther = wrong == "{}";
            Check.That(book.Came == 0 && feed.Unreadable == (isOther ? 0 : 1), $"{(wrong.Length > 60 ? wrong[..60] + "..." : wrong)}: no notification");
        }
    }

    /// <summary>Lines changed at random: anything may come of them, but an end and nothing thrown.</summary>
    private static void AnyBytes()
    {
        Check.Case("Lines of any bytes");
        byte[] line = Encoding.Latin1.GetBytes("\u0010GB({\"t\":\"notify\",\"id\":7,\"src\":\"Chat\",\"title\":\"A\\xe9\\u20ac\\7\",\"body\":atob(\"4unq6A==\"),\"actions\":[{\"title\":\"x\"}],\"reply\":true})");
        byte[] signs = "\"'\\{}[](),:x u0179atob="u8.ToArray();
        Random random = new(20261231);
        (NotificationBook book, PhoneFeed feed) = Make();
        string? thrown = null;
        for (int i = 0; i < 200000 && thrown is null; i++)
        {
            byte[] bent = line.AsSpan(0, random.Next(8) == 0 ? random.Next(line.Length + 1) : line.Length).ToArray();
            for (int j = random.Next(1, 5); j > 0 && bent.Length > 4; j--)
            {
                bent[random.Next(4, bent.Length)] = random.Next(2) == 0 ? signs[random.Next(signs.Length)] : (byte)random.Next(256);
            }

            try
            {
                feed.Take(bent);
            }
            catch (Exception exception)
            {
                thrown = $"{exception.GetType().Name} on {Encoding.Latin1.GetString(bent)}";
            }
        }

        Check.Null(thrown, "none throws");
        Check.That(book.Came > 10000 && feed.Unreadable > 10000, $"some are read, some are not ({book.Came}, {feed.Unreadable})");
    }

    private static void Book()
    {
        Check.Case("The book");
        long now = 1000;
        List<int> told = [];
        NotificationBook book = new(() => now)
        {
            Dismissed = told.Add
        };
        Check.That(book.All().Length == 0 && !book.TakeArrival() && book.TakeUnseen(out int others) is null && others == 0, "is empty");
        int revision = book.Revision;
        book.Add(new PhoneNotification(1, "C", "One", string.Empty));
        now += 61500;
        book.Add(new PhoneNotification(2, "C", "Two", string.Empty));
        Check.That(Ids(book) == "2 1" && book.Revision != revision, "the last that came is first");
        Check.That(book.AgeOf(book.All()[1]) == 61 && book.AgeOf(book.All()[0]) == 0, "each knows since when it is there");
        Check.That(book.TakeArrival() && !book.TakeArrival(), "an arrival is told once");
        Check.That(book.TakeUnseen(out others)?.Id == 2 && others == 1, "the last is to be shown, and says there is another");
        Check.That(book.TakeUnseen(out others) is null && others == 0, "once");

        book.Add(new PhoneNotification(3, "C", "Three", string.Empty));
        book.Add(new PhoneNotification(4, "C", "Four", string.Empty));
        book.TakeBack(4);
        Check.That(book.TakeUnseen(out others)?.Id == 3 && others == 0 && told.Count == 0, "one the phone took back is not shown, and the phone is told nothing");
        book.Add(new PhoneNotification(5, "C", "Five", string.Empty));
        book.TakeBack(1);
        Check.That(book.TakeUnseen(out others)?.Id == 5 && others == 0, "one that was shown goes, and the other is still to be");
        revision = book.Revision;
        book.Add(new PhoneNotification(6, "C", "Six", string.Empty));
        int added = book.Revision;
        book.TakeBack(6);
        Check.That(added != revision && book.Revision != added && book.TakeUnseen(out others) is null, "each that comes or goes changes the book");
        revision = book.Revision;
        book.TakeBack(1);
        Check.Equal(revision, book.Revision, "one that is not there changes nothing");

        book.Add(new PhoneNotification(3, "C", "Three again", string.Empty));
        Check.That(Ids(book) == "3 5 2" && book.All()[0].Title == "Three again" && book.TakeUnseen(out others)?.Id == 3 && others == 0, "the same id takes the place of the one before");
        Check.That(book.Dismiss(5) && !book.Dismiss(5) && !book.Has(5) && book.Has(3) && told.SequenceEqual([5]) && book.DismissedHere == 1, "one that is dismissed goes, and is told once");
        book.DismissAll();
        Check.That(book.All().Length == 0 && told.SequenceEqual([5, 3, 2]) && book.DismissedHere == 3, "or all of them");

        for (int i = 0; i < 50; i++)
        {
            book.Add(new PhoneNotification(100 + i, "C", "x", string.Empty));
        }

        Check.That(book.All().Length == NotificationBook.Most && book.All()[0].Id == 149 && book.All()[^1].Id == 130, "it keeps the last twenty");
        Check.That(book.TakeUnseen(out others)?.Id == 149 && others == 19, "and counts no other");
        book.Add(new PhoneNotification(200, "C", "x", string.Empty));
        told.Clear();
        book.Clear();
        Check.That(book.All().Length == 0 && told.Count == 0 && !book.TakeArrival() && book.TakeUnseen(out others) is null, "emptied, it tells nobody and has nothing to show");
        Check.That(!book.Has(200) && book.Revision > revision, "and says it changed");
    }

    private static void OverALink()
    {
        Check.Case("Notifications over a link");
        FakeController chip = new();
        FakeDelay delay = new();
        PhoneLink link = new(new HciPort(chip, delay), SessionChecks.ChipAddress, "Espruino Gliese", RandomNumberGenerator.Fill, new ListLog(), () => delay.Total);
        (NotificationBook book, PhoneFeed feed) = Make();
        feed.Join(link);
        Check.Null(link.Start(), "the watch is on the air");
        void Step()
        {
            delay.Wait(10000);
            if (link.Step() is string failure)
            {
                Check.Null(failure, "the watch goes on");
            }
        }

        FakePhone phone = Paired(chip, link, Step);
        Write(chip, Step, Notify(1, "One"));
        Write(chip, Step, Notify(2, "Two"));
        Check.Equal("2 1", Ids(book), "they come");
        book.Dismiss(1);
        Step();
        Check.That(!Told(chip).Contains("DISMISS", StringComparison.Ordinal), "a phone that does not listen is told nothing yet");
        chip.Send(LinkPackets.Attributes, [0x12, 0x0C, 0x00, 0x01, 0x00]);
        Step();
        Step();
        Check.Equal("{\"t\":\"notify\",\"id\":1,\"n\":\"DISMISS\"}\r\n", Told(chip), "it is as soon as it does");

        for (int i = 10; i < 30; i++)
        {
            Write(chip, Step, Notify(i, "x"));
        }

        int before = chip.Sent.Count;
        book.DismissAll();
        for (int i = 0; i < 60; i++)
        {
            Step();
        }

        string told = Told(chip, before);
        Check.That(Enumerable.Range(10, 20).All(id => told.Contains($"\"id\":{id},\"n\":\"DISMISS\"}}\r\n", StringComparison.Ordinal)) && told.Count(sign => sign == '\n') == 20, "of twenty at once, each");
        Check.Equal(0, link.Packets!.Refused, "with room for all");

        for (int i = 60; i < 80; i++)
        {
            Write(chip, Step, Notify(i, "x"));
        }

        // The chip says that nothing leaves for a while: the lines wait their turn.
        chip.SaysLeft = false;
        before = chip.Sent.Count;
        book.DismissAll();
        for (int i = 0; i < 60; i++)
        {
            Step();
        }

        Check.That(link.Packets!.Waiting is > 0 and < 5, "of twenty, one line waits for the chip at a time");
        chip.SaysLeft = true;
        chip.Left();
        for (int i = 0; i < 60; i++)
        {
            Step();
        }

        Check.That(Told(chip, before).Count(sign => sign == '\n') == 20 && link.Packets!.Refused == 0 && chip.PastTheRoom == 0, "and the others follow once it has room");

        Write(chip, Step, Notify(40, "x"));
        chip.Disconnect();
        Step();
        Check.Equal("40", Ids(book), "they stay when the phone leaves");
        Check.That(book.Dismiss(40) && !link.Say([1]), "one can be dismissed, which the phone does not hear");
        chip.Connect();
        Step();
        Check.That(phone.Encrypt(), "the phone comes back");
        before = chip.Sent.Count;
        chip.Send(LinkPackets.Attributes, [0x12, 0x0C, 0x00, 0x01, 0x00]);
        Step();
        Step();
        Check.That(!Told(chip, before).Contains("DISMISS", StringComparison.Ordinal), "nor later");

        // It leaves with a line that waits for it to listen.
        chip.Disconnect();
        Step();
        chip.Connect();
        Step();
        Check.That(phone.Encrypt() && link.Say("old\n"u8.ToArray()), "a line waits for the phone to listen");
        chip.Disconnect();
        Step();
        chip.Connect();
        Step();
        Check.That(phone.Encrypt(), "it leaves before it does, and comes back");
        before = chip.Sent.Count;
        chip.Send(LinkPackets.Attributes, [0x12, 0x0C, 0x00, 0x01, 0x00]);
        Step();
        Step();
        Check.Equal(string.Empty, Told(chip, before), "the line went with the link it was for");

        Write(chip, Step, Notify(41, "x"));
        for (int i = 0; i < 40; i++)
        {
            link.Say([(byte)'x', (byte)'\n']);
        }

        Check.That(!link.Say([1]), "no more wait to be told than there is room for");
        link.Forget();
        Step();
        Check.Equal(string.Empty, Ids(book), "the phone forgotten, so are they");
        Write(chip, Step, Notify(42, "x"));
        Check.Equal(string.Empty, Ids(book), "and what it still says");
        chip.Disconnect();
        Step();

        Paired(chip, link, Step);
        Write(chip, Step, Notify(50, "x"));
        chip.Disconnect();
        Step();
        Paired(chip, link, Step);
        Check.Equal(string.Empty, Ids(book), "another phone does not find those of the one before");
    }

    private static void Same(string said, string expected, string what)
    {
        Check.Equal(expected, Read(said), what);
    }

    /// <summary>A line's notification as the book has it.</summary>
    private static string Read(string said)
    {
        (NotificationBook book, PhoneFeed feed) = Make();
        feed.Take(Encoding.Latin1.GetBytes($"\u0010GB({said})"));
        return book.All() is [PhoneNotification one] ? $"{one.Id}|{one.App}|{one.Title}|{one.Text}" : $"{book.All().Length} notifications, {feed.Unreadable} not read";
    }

    private static string Nested(string start, string end, int depth)
    {
        return string.Concat(Enumerable.Repeat(start, depth)) + "1" + string.Concat(Enumerable.Repeat(end, depth));
    }

    private static (NotificationBook Book, PhoneFeed Feed) Make()
    {
        NotificationBook book = new(static () => 0);
        return (book, new PhoneFeed(book));
    }

    private static string Ids(NotificationBook book)
    {
        return string.Join(' ', book.All().Select(notification => notification.Id));
    }

    private static string Notify(int id, string title)
    {
        return $"\u0010GB({{\"t\":\"notify\",\"id\":{id},\"src\":\"Chat\",\"title\":\"{title}\"}})\n";
    }

    private static FakePhone Paired(FakeController chip, PhoneLink link, Action step)
    {
        chip.Connect();
        step();
        FakePhone phone = new(chip, link.Address, step);
        Check.That(phone.Finish(phone.Start(), uint.Parse(link.Code!, CultureInfo.InvariantCulture)) == 0 && phone.Encrypt(), "a phone is paired");
        return phone;
    }

    /// <summary>What the watch told the phone at the line's end, from a place in what it sent on.</summary>
    private static string Told(FakeController chip, int from = 0)
    {
        return string.Concat(chip.Sent.Skip(from).Where(sent => sent.Channel == LinkPackets.Attributes && sent.Payload is [0x1B, 0x0B, 0x00, ..]).Select(sent => Encoding.Latin1.GetString(sent.Payload[3..])));
    }

    private static void Write(FakeController chip, Action step, string text)
    {
        foreach (byte[] piece in Encoding.Latin1.GetBytes(text).Chunk(20))
        {
            chip.Send(LinkPackets.Attributes, [0x52, 0x09, 0x00, .. piece]);
        }

        step();
    }
}
