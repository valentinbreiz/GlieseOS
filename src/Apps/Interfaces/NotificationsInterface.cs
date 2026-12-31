// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using GlieseOS.Apps.Abi;
using GlieseOS.Notifications;
using GlieseOS.Wasm;

namespace GlieseOS.Apps.Interfaces;

/// <summary>
/// The "notifications" interface: the notifications of the phone paired with the device
/// (<see cref="NotificationBook"/>). The system shows each as it comes, whatever app there is; an
/// app lists them and dismisses them. An id no notification has is answered and stops nothing: the
/// phone can take one back at any time.
/// </summary>
internal static class NotificationsInterface
{
    public const string Name = "notifications";

    // A notification as the world's record lays it in the app's memory: id, app, title and text
    // (an address and a length each), age.
    private const int NotificationSize = 32;
    private const int NotificationAlignment = 4;
    private const int IdOffset = 0;
    private const int AppOffset = 4;
    private const int TitleOffset = 12;
    private const int TextOffset = 20;
    private const int AgeOffset = 28;

    /// <param name="writer">Writes what a function returns into the app's memory.</param>
    public static WasmImports Create(NotificationBook book, AppWriter writer)
    {
        WasmImports imports = new(AppAbi.Interface(Name));
        imports.AddFunction("revision", 0, (memory, arguments) => book.Revision);

        // all(result): the list's address and its count are written at "result".
        imports.AddAction("all", 1, (memory, arguments) => WriteAll(book, writer, arguments[0]));

        // dismiss(id): 1 when there was one.
        imports.AddFunction("dismiss", 1, (memory, arguments) => book.Dismiss(arguments[0]) ? 1 : 0);
        imports.AddAction("dismiss-all", 0, (memory, arguments) =>
        {
            book.DismissAll();
            return 0;
        });
        return imports;
    }

    private static int WriteAll(NotificationBook book, AppWriter writer, int result)
    {
        const string Function = "notifications.all";

        writer.Require(result, 2 * sizeof(int), Function);
        PhoneNotification[] all = book.All();
        int list = writer.Allocate(NotificationAlignment, all.Length * NotificationSize, Function);
        for (int i = 0; i < all.Length; i++)
        {
            PhoneNotification notification = all[i];
            int record = list + (i * NotificationSize);
            writer.WriteInt32(record + IdOffset, notification.Id, Function);
            writer.WriteText(record + AppOffset, notification.App, Function);
            writer.WriteText(record + TitleOffset, notification.Title, Function);
            writer.WriteText(record + TextOffset, notification.Text, Function);
            writer.WriteInt32(record + AgeOffset, (int)book.AgeOf(notification), Function);
        }

        writer.WriteList(result, list, all.Length, Function);
        return 0;
    }
}
