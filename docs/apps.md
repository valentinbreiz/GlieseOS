# Apps

A tap on the watch face shows the watch's apps: Clock, About, Settings and the Store, then what the Store installed. All but [Clock](#clock), which is the watch's own, are the apps of [PegasiOS](https://github.com/valentinbreiz/PegasiOS), the phone system built on the same UI kit. The screen of each of those is the phone's own layout file, which the watch draws its own way. Three files were changed: Settings', for what [the watch sets](#the-settings) and the phone does not, About's, which has a card for [the battery](battery.md), and one label of the Store's.

<p align="center">
  <img src="images/watch-apps.png" width="860" alt="The watch face, the list of the apps, About, Settings, the accent colors, Files, its commands and a dialog, each on the round panel">
</p>

On the watch the finger is read by [the touchscreen's drivers](touch.md). In a virtual machine a mouse stands in for it, and what this page says was checked there.

## What an app is made of

An app is a package: a layout file that describes its screen, and a WebAssembly module that fills the screen and answers its events. The module never draws. It finds the elements of its layout by their `id` and changes what they say.

| App | Its code |
|---|---|
| The Store, and all it installs | the package's own module, the very file the phone runs |
| About, Settings | a class of the kernel, `src/Apps/<Name>Sample.cs`, since they are about the watch |
| Clock | classes of the kernel, `src/Apps/Clock/`, since an alarm rings whether the app is open or not |

`src/Runtime/` runs the modules. It is PegasiOS's own code, taken from its repository at commit `b82b3d2`: the interpreter behind an interface ([WACS](https://github.com/kelnishi/WACS)), the functions of the system a module may import, the packages, the repository. A module has 4 MiB of memory at most, a limit to what one call may run, and reaches nothing its package does not name. One that stops leaves a screen that says why, and the watch goes on.

Four things differ from the phone:

- The storage is in memory (`src/Runtime/Storage/MemoryStore.cs`), 32 MB at most. The kernel has no driver for the watch's own storage and touches nothing of it, so the apps that were installed are gone once the watch restarts.
- The network is the watch's (`src/Runtime/Network/WatchDownloads.cs`).
- There is no game console. A package that asks for an interface the watch does not have is not listed, which leaves the phone's games out.
- One app is open at a time. Leaving it ends it.

## The Store

The Store reads `https://aura.valentin.bzh/pegasi`, the repository PegasiOS reads. A tap on an app shows its page, with a button that installs it, updates it or opens it, and Remove at the end. An app that is installed has a row in the list of the watch's apps.

<p align="center">
  <img src="images/watch-store.png" width="860" alt="The Store's list, the question before an install, the page of Files once it is installed, Files open, and its row in the list of the apps">
</p>

The download is over HTTPS, and the server's certificate is checked, its dates included. The watch's clock starts in 2018, so the watch first asks a time server for the time (`src/NetworkTime.cs`), as soon as it has an address. Without an answer the Store says that the repository did not answer.

## Clock

Clock has four parts. Its first page says what each is doing.

<p align="center">
  <img src="images/watch-clock.png" width="860" alt="Clock's first page, an alarm, the timer ringing over the watch, the stopwatch with its laps, and the time in other cities">
</p>

| Part | What it does |
|---|---|
| Alarms | up to 20, each at a time typed on keys, once or on the days chosen. A switch in the list turns one off and back on |
| Timer | seven lengths a tap starts, or one that is typed, up to a day. It is paused, given a minute more, cancelled |
| Stopwatch | hundredths of a second, and up to 99 laps |
| World clock | the time and the day in the cities chosen, of 51, and how far each is from the watch's |

What is timed belongs to the watch and not to the app (`src/Timekeeping/`): an app that is left ends, and the alarms, the timer and the stopwatch go on. When an alarm or the timer rings, it takes the whole panel, over the face or whatever app is open, and what it covered comes back as it was. The panel goes from black to the accent and back, once a second, until it is answered. Stop ends it. Snooze puts an alarm off for ten minutes, and a timer takes a minute more. Back does the same as Snooze, so that no gesture made by mistake stops an alarm.

The kernel has no driver for the watch's speaker nor for its vibrator: an alarm makes no sound and does not vibrate.

The timer and the stopwatch count on the processor's counter, which setting the clock does not move. The alarms follow the clock the watch shows. One whose minute passed while the kernel waited for an app rings late, up to ten minutes; what a clock that is set goes over does not ring.

A city's time comes from its difference with UTC and from the rule of its summer time in 2026 (`src/Timekeeping/WorldCity.cs`). The bench compares the 51 with the time zone database, each half hour until the end of 2030. The watch itself has a time zone and no summer time: [Settings](#the-settings) sets it, and the other cities are right once it is.

A length of time is typed from its end, as on a kitchen timer: `500` is 5:00 and `13000` is 1:30:00.

## How the watch draws a layout

A layout has no coordinates. It names elements and the order they come in, and the system places them. The phone stacks them in a screen that is higher than wide, between a status bar and a navigation bar. The watch puts them in one column that scrolls as a whole, on a round panel, where a row is as wide as the circle leaves room for at its height.

| Element | On the phone | On the watch |
|---|---|---|
| `Screen`, `Page` | a title under the status bar | the time, then the title, at the top of the column |
| `Label` | a line of text | a line in the middle of the column, on two lines when it is long, smaller when it is `dim`, and larger with `size="large"`, which only Clock's file has |
| `Card`, `Row` | a panel of rows, the label on the left and the value on the right | each row a shape of its own, the label over the value |
| `Switch` | at the right of its row | the same |
| `Swatches` | a grid of squares | discs, five a row, with a ring on the one chosen |
| `ListBox` | a frame that scrolls its own rows | its rows are rows of the column, and what the phone writes at the right of a row goes on a second line |
| `Button`, `Stack` | a button, and elements side by side or one under the other | a round-ended button in the middle of the column, which fills while an install goes; the buttons of a horizontal `Stack` are side by side when their words leave room, and what another `Stack` holds is one under the other |
| `TextArea` | a text the keyboard changes | the text, to read |
| `CommandBar`, `Command` | a bar that stays at the bottom of the screen | round buttons at the bar's place in the column, each with its word under it |
| `Dialog`, `TextField` | a box in the middle of the screen | the whole panel, with a round button that leaves and the button that goes on. A field that holds an address, a time, a date or a length of time has keys under it: the digits, what separates two numbers, and one that takes a character away, or all of them when the finger stays |

What nears the top or the bottom of the panel fades while the column goes on that way, and a mark on the right edge says how far the column is scrolled.

The components are those of the [UI kit](https://github.com/aura-systems/Aura.UI#touch-components), the ones the phone has: the kit reads the layout, and arranges it in a column for a watch (`TouchStyle.ForWatch`). `src/WatchSkin.cs` gives it the skin and the colors. The pictures (the icons of a list, the glyphs of the commands, the switch, the marks) are those of PegasiOS's skin, read from `Resources/Themes/`. The shapes around them are drawn in code, since the skin's are sized for a phone.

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

The accent, as on the phone: the skin's pictures are painted in it (by the kit, with the mask PegasiOS's skin comes with), and the shapes the watch draws take it.

<p align="center">
  <img src="images/watch-accent.png" width="645" alt="Pink chosen in Settings, then the list of the apps and Files in a selection, all in that accent">
</p>

The page of the network shows how the watch is on it at that moment: the network's name, or why the watch is on none, and the address, the mask, the gateway and the DNS server in use. It follows what happens while it is open. A DHCP server gives the address, asked again until one does. With the switch off, or once an address was typed, the watch takes the four set by hand, until it restarts; with the switch back on, it lets them go and asks a server again. What is no address is refused, and the watch keeps the one it has. `src/WatchNetwork.cs` does it, on a thread of its own: a screen says what it wants and never waits.

<p align="center">
  <img src="images/watch-network.png" width="860" alt="The page of the network in a virtual machine, on the bench's made-up network: the address a server gave, the note under the rows, an address typed on the keys, and the page once it was set by hand">
</p>

Which WiFi network the watch joins is not a setting yet: [the build says it](wifi.md).

The time and the date are the network's while the switch of Date & time is on: the watch asks a time server (NTP) as soon as it has an address, and the page says which one answered. With the switch off it asks none, and the clock goes on from where it is. A tap on the row of the time or of the date sets it by hand and turns the switch off, on keys that put the colon and the slashes in by themselves: `1842` is 18:42, `942` is 9:42, `26122026` is 26/12/2026. A time that is set starts its minute. What is no time or no date is refused, and the clock stays as it is. The time zone and the 24-hour clock change every clock of the watch: the face, the top of each screen, the list of the zones.

`src/WatchClock.cs` is that clock. The machine's own, which Cosmos reads once at the start, is no time at all on the watch: its firmware gives the 31st of December 2018 plus what the processor's counter counted, which goes on across a restart. So the kernel's clock is moved to the time a server of the network gives, in UTC, and the time zone is the one thing left to choose. When no server gave it, a time set by hand moves the kernel's clock too, since the Store checks a certificate's dates against it. All of it is kept in memory, and nothing is written to the machine.

Personalization has the phone's two choices, for what a watch has in place of Start. The apps of the list are in the accent, or in the three colors of the phone's tiles in turn. The face has a wallpaper: none, PegasiOS's picture, or an animated one.

<p align="center">
  <img src="images/watch-settings.png" width="860" alt="In a virtual machine: a time typed on its keys, the page of the date and the time once both were set, the list of the apps in three colors, and the face with its picture on a clock of 12 hours">
</p>

## The animated wallpaper

The animated wallpaper is [Beautiful Fractals](https://github.com/alex-titarenko/beautifulfractals), Alex Titarenko's screensaver: its 64 figures, one after another in an order taken at random. Each draws itself in some six seconds, stays for three, and the next one comes.

<p align="center">
  <img src="images/watch-wallpaper.png" width="860" alt="In a virtual machine: the page of the date and the time with its switch for the network's time, the page of the wallpapers, and the face over a Mandelbrot set that grows until it fills the panel">
</p>

`src/Fractals/` has the figures, with the screensaver's formulas and its list (`FractalCatalog.cs`). Four things differ from it:

- A figure is drawn a little at a time, in the kernel's own loop. A pass works on it for 8 ms at most, then reads the finger. The heaviest regions of the Mandelbrot set take longer than their six seconds.
- A figure appears all over the panel at once, where the screensaver goes from one edge to the other. The sets that are a color for each pixel grow from their finest parts (`PixelFront.cs`), a curve is drawn by 24 pens, and squares, triangles and grains come in any order.
- A figure that has an outline is made to fill the circle of the panel.
- The background is black, and no color is lighter than half of white, so that the time is read over any figure.

The figures go on only while the face is shown. `tests/WifiBench` draws all of them on Linux and checks each: `FractalChecks.cs`.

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
[Store] install Files: done
[GlieseOS] frames 237, 6648 us each
```

The Store needs a virtual machine with a network card: `-netdev user,id=n0 -device virtio-net-device,netdev=n0`.

## What is missing

- A storage that lasts. What was installed, every setting and every alarm is gone once the watch restarts.
- A sound, or a vibration, for an alarm.
- A keyboard. Only an address, a time, a date and a length of time can be typed, on keys of their own. The Text Editor shows a text and writes none, and Files cannot name a folder.
- `Wasm4` and `GamePad`, the elements of the phone's games.
- The Store and its apps say "the phone" where they mean the watch: the words are in their modules.
- A name longer than its row is cut, with an ellipsis.
