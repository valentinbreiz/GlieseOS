# Apps

A tap on the watch face shows the watch's apps: About, Settings and Files. They are the apps of [PegasiOS](https://github.com/valentinbreiz/PegasiOS), the phone system built on the same UI kit. Each one's screen is the phone's own layout file, which the watch draws its own way. Only Settings' was changed, for what [the watch sets](#the-settings) and the phone does not.

<p align="center">
  <img src="images/watch-apps.png" width="860" alt="The watch face, the list of the apps, About, Settings, the accent colors, Files, its commands and a dialog, each on the round panel">
</p>

On the watch the finger is read by [the touchscreen's drivers](touch.md). In a virtual machine a mouse stands in for it, and what this page says was checked there.

## What an app is made of

On PegasiOS an app is a package: a layout file that describes its screen, and a WebAssembly module that fills the screen and answers its events. The module never draws. It finds the elements of its layout by their `id` and changes what they say.

The watch has the first half of that.

| Part | On the watch |
|---|---|
| The layout | `Resources/Apps/<Name>/<Name>.xml`, the file of PegasiOS's `apps/<Name>/`, byte for byte but for Settings' |
| The code | a class of the kernel, `src/Apps/<Name>Sample.cs`, in place of the module |

The watch has no engine for a module yet. Each sample class does what the app's module does on the phone, with values of its own where the module asks the system: About's rows on the machine are a Pixel Watch 3's data sheet and not what the kernel found, and Files shows folders and files that exist in memory only. The network is the watch's own, in About as in Settings.

A sample class reaches its screen the way a module does, under the names of PegasiOS's SDK, so that the same code can later run from the module:

```csharp
app.Find("memory").SetText("2048 MB");
app.On("open", OnOpen);
app.Find("sections-list").SetRows(rows);
app.Find("delete-dialog").Show();
```

## How the watch draws a layout

A layout has no coordinates. It names elements and the order they come in, and the system places them. The phone stacks them in a screen that is higher than wide, between a status bar and a navigation bar. The watch puts them in one column that scrolls as a whole, on a round panel, where a row is as wide as the circle leaves room for at its height.

| Element | On the phone | On the watch |
|---|---|---|
| `Screen`, `Page` | a title under the status bar | the time, then the title, at the top of the column |
| `Label` | a line of text | a line in the middle of the column, on two lines when it is long, smaller when it is `dim` |
| `Card`, `Row` | a panel of rows, the label on the left and the value on the right | each row a shape of its own, the label over the value |
| `Switch` | at the right of its row | the same |
| `Swatches` | a grid of squares | discs, five a row, with a ring on the one chosen |
| `ListBox` | a frame that scrolls its own rows | its rows are rows of the column, and what the phone writes at the right of a row goes on a second line |
| `CommandBar`, `Command` | a bar that stays at the bottom of the screen | round buttons at the bar's place in the column, each with its word under it |
| `Dialog`, `TextField` | a box in the middle of the screen | the whole panel, with a round button that leaves and the button that goes on. A field that holds an address, a time or a date has keys under it: the digits, what separates two numbers, and one that takes a character away, or all of them when the finger stays |

What nears the top or the bottom of the panel fades while the column goes on that way, and a mark on the right edge says how far the column is scrolled.

`src/Layout/WatchLayout.cs` reads a layout, and each kind of element is a class of `src/Ui/Blocks/`. The pictures (the icons of a list, the glyphs of the commands, the switch, the marks) are those of PegasiOS's skin, read from `Resources/Themes/`. The shapes around them are drawn in code, since the skin's are sized for a phone.

## Getting around

The watch has no Back and no Home button.

| Gesture | What it does |
|---|---|
| A tap on the face | shows the apps |
| A tap | opens an app, a row, a command, however long the finger stays |
| A finger that stays half a second on a row of Files | starts a selection |
| A finger that moves up or down | scrolls, and the column goes on by itself after a flick |
| The screen pulled to the right from the panel's left edge | Back: out of a dialog, to the page above, out of the app, then back to the face |

An app that is left ends. It starts afresh the next time it is opened.

## The settings

Settings changes the watch's settings, which `src/WatchSettings.cs` keeps in memory until the watch restarts. Each is applied at once.

The accent, as on the phone: the skin's pictures are painted in it (`src/Ui/AccentPainter.cs`, with the mask PegasiOS's skin comes with), and the shapes the watch draws take it, the ring of the face included.

<p align="center">
  <img src="images/watch-accent.png" width="860" alt="Pink chosen in Settings, then the watch face, the list of the apps and Files in a selection, all in that accent">
</p>

The page of the network shows how the watch is on it at that moment: the network's name, or why the watch is on none, and the address, the mask, the gateway and the DNS server in use. It follows what happens while it is open. A DHCP server gives the address, asked again until one does. With the switch off, or once an address was typed, the watch takes the four set by hand, until it restarts; with the switch back on, it lets them go and asks a server again. What is no address is refused, and the watch keeps the one it has. `src/WatchNetwork.cs` does it, on a thread of its own: a screen says what it wants and never waits.

<p align="center">
  <img src="images/watch-network.png" width="860" alt="The page of the network in a virtual machine, on the bench's made-up network: the address a server gave, the note under the rows, an address typed on the keys, and the page once it was set by hand">
</p>

Which WiFi network the watch joins is not a setting yet: [the build says it](wifi.md).

The time and the date are set by a tap on their row of Date & time, on keys that put the colon and the slashes in by themselves: `1842` is 18:42, `942` is 9:42, `26122026` is 26/12/2026. A time that is set starts its minute. What is no time or no date is refused, and the clock stays as it is. The time zone and the 24-hour clock change every clock of the watch: the face, the top of each screen, the list of the zones.

`src/WatchClock.cs` is that clock. The machine's own, which Cosmos reads once at the start, is taken for UTC. On the watch it is no time at all: its firmware gives the 31st of December 2018 plus what the processor's counter counted, which goes on across a restart, so the date has to be set as well as the time. What is set by hand is a difference kept in memory. Nothing is written to the machine, so a watch that restarts has its machine's time again, in UTC, until it is set again.

The two switches of Personalization are the phone's, for what a watch has in place of Start. The apps of the list are in the accent, or in the three colors of the phone's tiles in turn. The face is black, or shows PegasiOS's wallpaper behind the time.

<p align="center">
  <img src="images/watch-settings.png" width="860" alt="In a virtual machine: a time typed on its keys, the page of the date and the time once both were set, the list of the apps in three colors, and the face with its picture on a clock of 12 hours">
</p>

## Trying it in a virtual machine

```bash
git clone https://github.com/aura-systems/Aura.UI
git clone https://github.com/valentinbreiz/GlieseOS
cd GlieseOS
dotnet build -r linux-arm64 -p:CosmosEnableUART=true
```

`-p:CosmosEnableUART=true` turns on the serial log, which the project keeps off for the watch. Then, with the QEMU of the Cosmos tools:

```bash
Q=~/.cosmos/tools/qemu
LD_LIBRARY_PATH=$Q/lib $Q/qemu-system-aarch64.real -L $Q/share/qemu \
  -M virt -cpu cortex-a72 -m 1G -bios $Q/share/qemu/edk2-aarch64-code.fd \
  -drive if=none,id=cd,format=raw,readonly=on,file=bin/Debug/net10.0/linux-arm64/cosmos/GlieseOS.iso \
  -device virtio-scsi-pci -device scsi-cd,drive=cd,bootindex=0 \
  -device virtio-keyboard-device -device virtio-mouse-device -device ramfb \
  -serial file:uart.log -display sdl
```

The virtual machine's screen is 800x600. A screen that is not square is not the watch's, so the kernel shows a panel of 408x408, the 41 mm watch's, in its middle. A click in the window takes the mouse and Ctrl+Alt+G gives it back. A white ring marks where the pointer is.

The serial log says what the watch shows and what an app does, and once a minute how many frames were drawn and how long one took:

```
[GlieseOS] screen Settings
[Settings] page personalization
[GlieseOS] accent Pink
[Files] open /Documents: 10
[GlieseOS] frames 237, 6648 us each
```

An app whose code throws is ended, with the reason in the log, and the watch goes back to the list of its apps.

## What is missing

- The modules. The apps' own code does not run: the sample classes stand in for it.
- A keyboard. A dialog that asks for a name comes with one in its field. Only an address, a time and a date can be typed, on keys of their own.
- `Button`, `Stack`, `TextArea`, `Wasm4` and `GamePad`. A layout that has one is refused by name, and the watch stays on the list of its apps. That leaves out the Store, the Task Manager, the Text Editor and the two games.
- `onEnd` of a `ListBox`, which has an app add rows as the list nears its end, and `onOpen` of a `Screen`, which gives an app a file to open.
- A name longer than its row is cut, with an ellipsis.
