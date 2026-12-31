# Settings

Settings changes how the system looks, how it tells the time, which WiFi network it is on, how it is with the phone paired over Bluetooth and how it takes its network address. It comes with the system, on the watch and on the phone.

<p align="center">
  <img src="../../docs/images/settings-app.png" alt="Settings running in GlieseOS" width="640"><br>
  <sub>Settings, in the PinePhone virtual machine: the page of the accent and the wallpaper, and the one of the date and the time.</sub>
</p>

Its first page lists the parts of the phone that have settings, each with what it is set to, and a tap opens one:

| Page | What it changes |
|---|---|
| Personalization | the accent color, one of ten; whether every app of the list, or tile of Start, takes it; the wallpaper: none, the picture, or the fractals |
| Date & time | the time from a server of the network, or a time and a date typed by hand; the time zone, one of 38, each shown with the time it is there; a clock of 24 or 12 hours |
| Network | the WiFi network, on a device whose WiFi the kernel drives: the ones around, with the password typed the first time; an address from a DHCP server, or one set by hand: the IP address, the subnet mask, the gateway and the DNS server, each typed in a dialog |
| Bluetooth, under Network | whether phones find the device; the phone that was paired, forgotten. A device with no Bluetooth does not show it |

Its code is about 1200 lines of C#, which make a module of 120 KB.

A change is in force when the finger lifts: the next frame has the new accent, Start with or without its picture, the clock in the new zone. The system keeps the settings on its storage, in `/System/Settings.txt`, and reads them when it starts. A storage with no volume, or the memory of a device with no disk, keeps nothing past a restart: the first page says so.

The accent is the color of the buttons, the switches, the pictures of the lists and what is selected. The skin is drawn once, in blue. For another accent the shell paints the skin's sheet again, when the phone starts and when the accent changes, from a mask `make skin` writes beside the sheet (`PegasiAccent.png`): how much of each pixel is the accent, and how much is the color of a pressed button. The sheet painted again is the one `scripts/make-skin.py` would draw in that accent, to one level of a channel.

The phone has no table of the world's time zones and of their summer times: a zone is its difference with UTC, and a change to summer time is made by hand.

An address set by hand is checked before the phone takes it: four numbers from 0 to 255 with a dot between two, and a mask that is ones then zeros. One that is not is refused, with a dialog that says why, and nothing changes. The phone keeps the address set by hand while a DHCP server gives one, and takes it again when the switch is turned off.

## What it reaches

An app reaches nothing of the system but the interfaces its manifest names. Settings' names four:

| Interface | What Settings does with it |
|---|---|
| `settings` | reads the settings, and changes them |
| `system` | reads the date and the time, how the device is on its network, and whether it is a watch or a phone |
| `wifi` | lists the networks around, joins one, leaves it, forgets one |
| `bluetooth` | reads how the device is with its phone, turns Bluetooth off and on, and has the phone forgotten |

Settings is an app like the others, with nothing of its own in the kernel: any app has the `settings` interface once its manifest asks for it. That includes the network's address, so the manifest says it before the app runs.

## Sources

| File | What it holds |
|---|---|
| `package.xml` | the manifest |
| `Settings.xml` | the screen: eight pages, a grid of colors, switches, and fifteen dialogs |
| `Program.cs` | what fills the pages and answers their events |
| `WifiPage.cs` | the same for the WiFi's page |
| `BluetoothPage.cs` | the same for the page of Bluetooth |
| `Settings.csproj` | the project: its code is in the namespace `SettingsApp`, since the SDK's class for the interface is `Settings` |

`make apps` builds the package into the kernel's image, under `Resources/Apps/Settings/`.

What Settings stands on in the kernel:

| Path | What it holds |
|---|---|
| [`src/Settings/`](../../src/Settings) | the phone's settings, the file they are kept in, the accents, and the check of an address |
| [`src/Apps/Interfaces/SettingsInterface.cs`](../../src/Apps/Interfaces/SettingsInterface.cs) | the `settings` interface |
| [`Touch/Theming/AccentPainter.cs`](https://github.com/aura-systems/Aura.UI/blob/main/src/Aura.UI/Touch/Theming/AccentPainter.cs), in the UI kit | the skin's sheet painted again in an accent |
| [`src/Shell/Phone/PhoneShell.cs`](../../src/Shell/Phone/PhoneShell.cs) | what the phone's shell does when a setting changed. `src/Shell/Watch/WatchShell.cs` is the watch's |
| [`src/Drivers/Bluetooth/Link/PhoneLink.cs`](../../src/Drivers/Bluetooth/Link/PhoneLink.cs) | the link with the phone |
| [`src/Network/NetworkLink.cs`](../../src/Network/NetworkLink.cs) | an address set by hand, or one from a DHCP server |
| [`src/Network/WifiNetworks.cs`](../../src/Network/WifiNetworks.cs) | the WiFi networks, and the ones the device knows |

The switch and the grid of colors are the UI kit's: `Switch` and `Swatches`, in [Aura.UI](https://github.com/aura-systems/Aura.UI)'s `src/Aura.UI/Touch/Lists/`.
