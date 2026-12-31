# Notifications

Notifications lists what the phone paired over Bluetooth has to say, the last that came first: who wrote, the app of the phone it is from, and how long ago it came. A tap on a row shows its text. The Store installs it.

- **Dismiss**, on the page of one, drops it on the phone too.
- **Clear all**, under the list, asks first, then does the same for each.
- One that is dismissed on the phone goes from the list, and from its page if it is open.

The notifications are the system's and not the app's: the watch shows each over its face as it comes, installed or not, and keeps the last 20 until it restarts or the phone is forgotten. [Bluetooth](../../docs/bluetooth.md#notifications) has how a phone is paired and what is kept of a notification. A device with no Bluetooth has none to list.

Its code is about 200 lines of C#, which make a module of 42 KB.

## What it reaches

| Interface | What Notifications does with it |
|---|---|
| `system` | reads the up time, for the ages to go on, and whether it is a watch or a phone |
| `notifications` | reads the notifications, dismisses one or all |

What they say is not written to the log.

## Sources

| File | What it holds |
|---|---|
| `package.xml` | the manifest |
| `Notifications.xml` | the screen: the list, the page of one, a dialog |
| `Program.cs` | what fills the pages and answers their events |

`make apps` builds the package under `packages/Notifications/`, which the Store installs once it is published.

What Notifications stands on in the kernel:

| Path | What it holds |
|---|---|
| [`src/Notifications/`](../../src/Notifications) | the notifications, and the lines of the phone they come from |
| [`src/Apps/Interfaces/NotificationsInterface.cs`](../../src/Apps/Interfaces/NotificationsInterface.cs) | the `notifications` interface |
