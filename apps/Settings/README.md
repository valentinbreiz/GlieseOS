# Settings

Settings changes how the phone looks, how it tells the time and how it takes its network address: the accent color, the tiles and the picture of Start, the time zone and the clock, and an address from a DHCP server or one set by hand. It is one of the three apps the phone comes with, behind the Settings tile.

<p align="center">
  <img src="../../docs/images/settings-app.png" alt="Settings running in PegasiOS" width="640"><br>
  <sub>Settings, in the PinePhone virtual machine: the accent turned green, then Start with every tile in it, no picture, and a clock of 12 hours.</sub>
</p>

Its first page lists the parts of the phone that have settings, each with what it is set to, and a tap opens one:

| Page | What it changes |
|---|---|
| Personalization | the accent color, one of ten; whether every tile of Start takes it; whether Start shows its picture |
| Date & time | the time zone, one of 38, each shown with the time it is there; a clock of 24 or 12 hours |
| Network | an address from a DHCP server, or one set by hand: the IP address, the subnet mask, the gateway and the DNS server, each typed in a dialog |

Its code is about 500 lines of C#, which make a module of 87 KB.

A change is in force when the finger lifts: the next frame has the new accent, Start with or without its picture, the clock in the new zone. The phone keeps the settings on its storage, in `/System/Settings.txt`, and reads them when it starts. A storage with no volume keeps nothing: the first page says so, and the phone is back to its own settings when it restarts.

The accent is the color of the buttons, the switches, the pictures of the lists and what is selected. The skin is drawn once, in blue. For another accent the shell paints the skin's sheet again, when the phone starts and when the accent changes, from a mask `make skin` writes beside the sheet (`PegasiAccent.png`): how much of each pixel is the accent, and how much is the color of a pressed button. The sheet painted again is the one `scripts/make-skin.py` would draw in that accent, to one level of a channel.

The phone has no table of the world's time zones and of their summer times: a zone is its difference with UTC, and a change to summer time is made by hand. The phone's clock is taken as UTC.

An address set by hand is checked before the phone takes it: four numbers from 0 to 255 with a dot between two, and a mask that is ones then zeros. One that is not is refused, with a dialog that says why, and nothing changes. The phone keeps the address set by hand while a DHCP server gives one, and takes it again when the switch is turned off.

## What it reaches

An app reaches nothing of the system but the interfaces its manifest names. Settings' names two:

| Interface | What Settings does with it |
|---|---|
| `settings` | reads the settings, and changes them |
| `system` | reads the date and the time in the phone's zone, and the address the phone has |

Settings is an app like the others, with nothing of its own in the kernel: any app has the `settings` interface once its manifest asks for it. That includes the network's address, so the manifest says it before the app runs.

## Sources

| File | What it holds |
|---|---|
| `package.xml` | the manifest |
| `Settings.xml` | the screen: five pages, a grid of colors, switches, and five dialogs |
| `Program.cs` | what fills the pages and answers their events |
| `Settings.csproj` | the project: its code is in the namespace `SettingsApp`, since the SDK's class for the interface is `Settings` |

`make apps` builds the package into the kernel's image, under `src/PegasiOS/Resources/Apps/Settings/`.

What Settings stands on in the kernel:

| Path | What it holds |
|---|---|
| [`src/PegasiOS/Settings/`](../../src/PegasiOS/Settings) | the phone's settings, the file they are kept in, the accents, and the check of an address |
| [`src/PegasiOS/Apps/Interfaces/SettingsInterface.cs`](../../src/PegasiOS/Apps/Interfaces/SettingsInterface.cs) | the `settings` interface |
| [`Touch/Theming/AccentPainter.cs`](https://github.com/aura-systems/Aura.UI/blob/main/src/Aura.UI/Touch/Theming/AccentPainter.cs), in the UI kit | the skin's sheet painted again in an accent |
| [`src/PegasiOS/Shell/PhoneShell.cs`](../../src/PegasiOS/Shell/PhoneShell.cs) | what the shell does when a setting changed |
| [`src/PegasiOS/Network/PhoneNetwork.cs`](../../src/PegasiOS/Network/PhoneNetwork.cs) | an address set by hand, or one from a DHCP server |

The switch and the grid of colors are the UI kit's: `Switch` and `Swatches`, in [Aura.UI](https://github.com/aura-systems/Aura.UI)'s `src/Aura.UI/Touch/Lists/`.
