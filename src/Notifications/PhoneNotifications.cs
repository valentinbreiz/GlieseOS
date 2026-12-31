using GlieseOS.Drivers.Bluetooth.Link;
using GlieseOS.Timekeeping;

namespace GlieseOS.Notifications;

/// <summary>The device's one book of the phone's notifications, and what fills it.</summary>
internal static class PhoneNotifications
{
    public static NotificationBook Book { get; } = new(static () => Timekeeper.Milliseconds);

    public static PhoneFeed Feed { get; } = new(Book);

    /// <summary>Has a link fill the book.</summary>
    public static void Use(PhoneLink link)
    {
        Feed.Join(link);
    }
}
