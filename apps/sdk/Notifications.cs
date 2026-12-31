// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

namespace GlieseOS.Sdk;

/// <summary>
/// The notifications of the phone paired with the device: the "notifications" interface. An app has
/// it when its package.xml asks, with &lt;Uses interface="notifications" /&gt;; without it, the app
/// is not loaded.
/// <para>
/// The system shows each one as it comes, on a watch, with no app. It keeps the last 20, until it
/// restarts or the phone is forgotten. They come and go while an app runs: look at
/// <see cref="Revision" /> on a timer, and name one by its id.
/// </para>
/// </summary>
public static class Notifications
{
    /// <summary>A number that is another each time the notifications change.</summary>
    public static uint Revision => NotificationsImports.Revision();

    /// <summary>The notifications, the last that came first.</summary>
    public static NotificationInfo[] All()
    {
        return NotificationsImports.All();
    }

    /// <summary>Drops one, on the phone too when it is there.</summary>
    /// <returns>False when no notification has that id any more.</returns>
    public static bool Dismiss(int id)
    {
        return NotificationsImports.Dismiss(id);
    }

    /// <summary>Drops them all, on the phone too when it is there.</summary>
    public static void DismissAll()
    {
        NotificationsImports.DismissAll();
    }
}
