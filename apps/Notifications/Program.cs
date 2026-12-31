// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System.Collections.Generic;
using GlieseOS.Sdk;

namespace NotificationsApp;

/// <summary>
/// Notifications: those of the phone paired over Bluetooth, and what each says. The screen is
/// Notifications.xml; this class fills it and answers its events. The notifications are the
/// system's, and come and go while the app is open: it looks at them once a second, and names the
/// one it shows by its id.
/// </summary>
internal static class Program
{
    private const int LookMilliseconds = 1000;

    private const uint SecondsInMinute = 60;
    private const uint MinutesInHour = 60;
    private const uint HoursInDay = 24;

    private const string NoneText = "No notifications. They come from the phone paired in Settings, Network, Bluetooth.";

    /// <summary>The notifications as they were last read, in the order of the rows.</summary>
    private static NotificationInfo[] s_all = [];

    // The elements of the layout.
    private static Element s_listPage;
    private static Element s_list;
    private static Element s_bar;
    private static Element s_page;
    private static Element s_title;
    private static Element s_text;
    private static Element s_age;

    /// <summary>The id of the one whose page is shown, null on the list.</summary>
    private static int? s_open;

    /// <summary>When the notifications were last read: their revision, and the minute their ages are of.</summary>
    private static uint s_revision;
    private static uint s_minute;

    /// <summary>What the system calls once, when the app is loaded.</summary>
    public static void Start()
    {
        s_listPage = App.Find("list-page");
        s_list = App.Find("list");
        s_bar = App.Find("bar");
        s_page = App.Find("page");
        s_title = App.Find("title");
        s_text = App.Find(Phone.Form == DeviceForm.Watch ? "long-text" : "text");
        s_age = App.Find("age");
        s_list.SetText(NoneText);

        App.On("open", OnOpen);
        App.On("back", OnBack);
        App.On("show", Fill);
        App.On("dismiss", OnDismiss);
        App.On("ask-clear", () => App.Find("clear-dialog").Show());
        App.On("clear", OnClear);
        App.Every(LookMilliseconds, OnLook);
        Fill();
    }

    private static void OnLook()
    {
        if (Notifications.Revision != s_revision || Minute != s_minute)
        {
            Fill();
        }
    }

    /// <summary>A minute of the device's own count: the ages change with it.</summary>
    private static uint Minute => Phone.Uptime / (SecondsInMinute * 1000);

    /// <summary>Reads the notifications, and fills the page that is shown with them.</summary>
    private static void Fill()
    {
        s_revision = Notifications.Revision;
        s_minute = Minute;
        s_all = Notifications.All();
        if (s_open is int id)
        {
            if (Find(id) is NotificationInfo notification)
            {
                s_age.SetText(AgeText(notification.Age));
                return;
            }

            // The phone took it back.
            ShowList();
        }

        List<ListRow> rows = [];
        foreach (NotificationInfo notification in s_all)
        {
            rows.Add(new ListRow(RowIcon.None, notification.Title, notification.App, AgeText(notification.Age)));
        }

        s_list.SetRows(rows);
        if (rows.Count == 0)
        {
            s_bar.Hide();
        }
        else
        {
            s_bar.Show();
        }
    }

    private static NotificationInfo? Find(int id)
    {
        foreach (NotificationInfo notification in s_all)
        {
            if (notification.Id == id)
            {
                return notification;
            }
        }

        return null;
    }

    private static void OnOpen()
    {
        int row = s_list.SelectedIndex;
        s_list.SelectedIndex = -1;
        if (row < 0 || row >= s_all.Length)
        {
            return;
        }

        NotificationInfo notification = s_all[row];
        s_open = notification.Id;
        s_page.SetText(notification.App);
        s_title.SetText(notification.Title);
        s_text.SetText(notification.Text);
        if (notification.Text.Length == 0)
        {
            s_text.Hide();
        }
        else
        {
            s_text.Show();
        }

        s_age.SetText(AgeText(notification.Age));
        s_page.Show();
    }

    private static void OnBack()
    {
        if (s_open is null)
        {
            App.Leave();
            return;
        }

        ShowList();
        Fill();
    }

    private static void OnDismiss()
    {
        if (s_open is int id)
        {
            Notifications.Dismiss(id);
            App.Log("dismissed");
        }

        ShowList();
        Fill();
    }

    private static void OnClear()
    {
        Notifications.DismissAll();
        App.Log("cleared");
        Fill();
    }

    private static void ShowList()
    {
        s_open = null;
        s_listPage.Show();
    }

    private static string AgeText(uint seconds)
    {
        uint minutes = seconds / SecondsInMinute;
        uint hours = minutes / MinutesInHour;
        return minutes == 0 ? "Now"
            : hours == 0 ? $"{minutes} min"
            : hours < HoursInDay ? $"{hours} h"
            : hours < 2 * HoursInDay ? "1 day"
            : $"{hours / HoursInDay} days";
    }
}
