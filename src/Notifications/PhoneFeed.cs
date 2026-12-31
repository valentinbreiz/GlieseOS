using System;
using System.Collections.Generic;
using System.Text;
using GlieseOS.Drivers.Bluetooth.Link;

namespace GlieseOS.Notifications;

/// <summary>
/// Fills the book with what the phone's app writes, one line each: <c>GB({"t":"notify",...})</c>
/// for a notification that came, <c>GB({"t":"notify-",...})</c> for one the phone does not have any
/// more. That is how the app Gadgetbridge speaks to a Bangle.js. Every other line is something the
/// device does not take, and is passed over. What is dismissed on the device is told the phone.
/// </summary>
internal sealed class PhoneFeed
{
    /// <summary>The most characters that are kept of a notification: the app sends 400 of its text.</summary>
    private const int MostOfApp = 40;
    private const int MostOfTitle = 100;
    private const int MostOfText = 600;

    /// <summary>What a line of the app starts with, after a byte that has a Bangle.js not write it back.</summary>
    private const byte Quiet = 0x10;

    /// <summary>What a notification with no app's name is said to be from.</summary>
    private const string SomeApp = "Phone";

    private readonly NotificationBook _book;

    public PhoneFeed(NotificationBook book)
    {
        _book = book;
    }

    /// <summary>The lines that were for the device, and were not what the app writes.</summary>
    public int Unreadable { get; private set; }

    /// <summary>Has a link's lines come here, and the phone told of what is dismissed on the device.</summary>
    public void Join(PhoneLink link)
    {
        link.Service.LineCame = Take;
        link.PhoneForgotten = _book.Clear;
        _book.Dismissed = id => link.Say(Dismissal(id));
    }

    /// <summary>Takes a line of the phone, without its end.</summary>
    public void Take(ReadOnlySpan<byte> line)
    {
        if (!line.IsEmpty && line[0] == Quiet)
        {
            line = line[1..];
        }

        ReadOnlySpan<byte> call = "GB("u8;
        if (!line.StartsWith(call))
        {
            return;
        }

        Dictionary<string, string> said = [];
        line = line[call.Length..];
        if (!ScriptReader.TryRead(line, said, out int length) || !line[length..].StartsWith(")"u8))
        {
            Unreadable++;
            return;
        }

        string? kind = said.GetValueOrDefault("t");
        if (kind is not ("notify" or "notify-"))
        {
            return;
        }

        if (!int.TryParse(said.GetValueOrDefault("id"), out int id))
        {
            Unreadable++;
        }
        else if (kind == "notify")
        {
            _book.Add(Read(id, said));
        }
        else
        {
            _book.TakeBack(id);
        }
    }

    /// <summary>The line that has the phone's app drop a notification.</summary>
    private static byte[] Dismissal(int id)
    {
        return Encoding.ASCII.GetBytes($"{{\"t\":\"notify\",\"id\":{id},\"n\":\"DISMISS\"}}\r\n");
    }

    /// <summary>
    /// What a notification says. Its title is who wrote or what it is about, by the first of those
    /// the phone gave, and what it is about goes over its text when both are there.
    /// </summary>
    private static PhoneNotification Read(int id, Dictionary<string, string> said)
    {
        string app = PlainText.Of(said.GetValueOrDefault("src"), MostOfApp);
        string subject = PlainText.Of(said.GetValueOrDefault("subject"), MostOfTitle);
        string text = PlainText.Of(said.GetValueOrDefault("body"), MostOfText, keepsLines: true);
        string title = string.Empty;
        foreach (string name in (string[])["title", "sender", "tel", "subject"])
        {
            if (title.Length == 0)
            {
                title = PlainText.Of(said.GetValueOrDefault(name), MostOfTitle);
            }
        }

        if (subject.Length != 0 && subject != title)
        {
            text = text.Length == 0 ? subject : $"{subject}\n{text}";
        }

        app = app.Length == 0 ? SomeApp : app;
        return new PhoneNotification(id, app, title.Length == 0 ? app : title, text);
    }
}
