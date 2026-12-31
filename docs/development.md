# Building and running

This page builds GlieseOS, boots it in a virtual machine as a phone and as a watch, checks a change without a window, then says where things are in the tree.

## Requirements

- The [.NET 10 SDK](https://dotnet.microsoft.com/download).
- The Cosmos tools (clang, lld, xorriso, QEMU with the ARM64 firmware): `dotnet tool install -g Cosmos.Tools`, then `cosmos install`.
- The Aura.UI repository cloned next to GlieseOS's: the kernel builds the UI kit from that clone. A build without it stops with a message that says so.
- To build the apps again (`make apps`), and only for that: the .NET SDK 10.0.303 or later. See [Writing an app in C#](writing-an-app.md#what-you-need).

## Build

```bash
make build    # output-arm64/GlieseOS.iso
make run      # build, then boot it as a phone in a QEMU window
make run-watch # build, then boot it as a watch
make shot     # build, boot as a phone without a window, save the screen to out/home.png
make skin     # draw the skin again, after a change to scripts/make-skin.py
make apps     # build the apps' packages again, after a change under apps/
```

The first build installs the Cosmos IL patcher of the pinned version under `.tools/`, so the global tools of the machine are not touched.

Do not build it against an older Cosmos: the collector of the releases before 3.0.101 has a defect that can halt the kernel once a module is loaded. On 3.0.97, opening the game did, each time. [On Cosmos 3.0.109](app-architecture.md#on-cosmos-30109) has what was measured.

`make build` turns on the serial log, which the project keeps off: on ARM64 Cosmos writes it to a device at the address QEMU's `virt` machine has one, and neither the watch nor the phone is that machine. It turns on PCI too, and the storage that comes with it, for the disk and the panel of the virtual machine: neither device has PCI, and [the watch does not start with it](touch.md#only-on-the-watch). A kernel for a real device is built with `dotnet build -r linux-arm64`.

## A watch or a phone

The image is the same. When it starts, the kernel asks `src/Hardware/DeviceForms.cs` what it is on: a machine it has drivers for is known by its device tree, which is the Pixel Watch 3 today, and any other by its panel. One at least half as high again as it is wide is a phone's. Any other is a watch's, a virtual machine's screen included, in whose middle the kernel shows the panel of 408x408 of the 41 mm watch.

`Kernel.cs` then opens the storage, the settings and the clock, starts the interface (`WatchShell` or `PhoneShell`, each an `IShell`), and runs it.

| | Watch | Phone |
|---|---|---|
| Interface | a face, a list of apps, one app at a time | a home screen, several apps open, two bars |
| Back | the screen pulled from the left edge | a button |
| Typing | a time, a date and a length of time are picked, with the crown or a finger. Keys for an address | a keyboard |
| Settings at first | apps in the accent, no wallpaper | tiles in three colors, the picture |
| Games | no console | the WASM-4 console |

A device with no disk keeps its files in memory, up to 32 MB: that is the watch, whose storage has no driver yet.

## The virtual machines

### The phone

[The Fairphone](fairphone.md#the-virtual-machine) has how the virtual machine compares with the phone. QEMU opens two windows: the tall one is the phone's panel, the other is the firmware's framebuffer, where the boot log is drawn. Click the panel to give it the mouse, and press Ctrl+Alt+G to take it back. The kernel log is on the terminal.

The mouse stands in for the finger: the pointer is where the finger is, a click is a tap. Its middle button is the phone's power key, which [opens a menu](shell.md#restart-and-shut-down) once it is held. Escape is Back.

The phone's disk is `emmc.img`, a sparse file of 32 GB at the root of the repository. `make run` and `vm-drive.py` create it blank when it is not there, and it keeps what the phone writes: delete it to start from a blank disk again. `--emmc PATH` gives either of them another image, which is how a check starts from a disk it knows.

The virtual machine has a network, behind QEMU's own NAT: the Store reaches the online repository through it. `--offline` boots either of them without one, as the phone itself is today.

### The watch

`make run-watch` opens one window of 800x600 with the watch's round panel in its middle. A click takes the mouse and Ctrl+Alt+G gives it back. Its wheel is the watch's crown, and its middle button the crown pressed, or held. A white ring marks where the pointer is. The kernel log is on the terminal, and `--offline` boots without a network. [Apps on the watch](apps.md#getting-around) has the gestures.

The script starts QEMU with `highmem=off`, as the phone's does. Without it QEMU puts its PCI window where Cosmos 3.0.109 cannot map it, and the kernel then finds no device at all, the mouse included.

## Checking a change

`scripts/vm-drive.py` boots the kernel as a phone without a window and plays steps on it (move the finger, tap, hold the main button, type a key, take a screenshot). It is how a change to the shell is checked. The finger starts at the center of the panel and `move` is relative, so this opens the About tile and saves what it shows:

```bash
python3 -I scripts/vm-drive.py --out out sleep=1 move=0,-272 sleep=0.4 tap sleep=0.8 shot=about
```

The shell and the apps write what they do on the serial line (`[GlieseOS] screen About`, `[TaskManager] end About`), which lands in `out/uart.log`.

Three benches run on Linux with `dotnet run`: `tests/TouchBench` has the touch drivers, `tests/BluetoothBench` the [Bluetooth](bluetooth.md) ones, and `tests/WifiBench` the WiFi and battery drivers, the main button, the alarms, what Clock counts, the memory of the processes, the texts of the time and the fractals.

## Where things are

| Path | What it holds |
|---|---|
| `src/Kernel.cs` | the kernel, the same on both devices: it opens what they share, then runs the interface of the one it is on |
| `src/Shell/Watch/`, `src/Shell/Phone/` | the two interfaces, which only place what the UI kit draws |
| `src/Apps/` | what an app is to the system: its package, the loaded app, how a value crosses to a module under `Abi/`, and the interfaces a module imports under `Interfaces/` |
| `src/Settings/`, `src/Timekeeping/` | the settings and the file they are kept in, the clock, the alarms and the timer |
| `src/Network/` | the address, the time from the network, and what downloads |
| `src/Storage/`, `src/Packages/`, `src/Processes/` | the storage, on a disk or in memory, the packages and the repository more come from, and the processes |
| `src/Hardware/` | what the kernel found of the machine, whether it is a watch or a phone, and its battery |
| `src/Drivers/` | the drivers, by what they drive |
| `src/Wasm/`, `src/Wasm4/` | the WebAssembly engine, and the WASM-4 console |
| `src/Fractals/` | the figures of the animated wallpaper |
| `src/Diagnostics/` | the report a watch gives on its network, in a build that asks for it |
| `Resources/` | the wallpapers, the skin, the font, the screen an alarm rings on, the power menu and the built packages of the apps the system comes with, which the kernel embeds |
| `packages/` | the built packages of the other apps, which the Store installs once they are published |
| `apps/` | the sources of the apps that come as packages, each with a README, and `sdk/`, what their code is compiled with: the system's interfaces in WIT and the classes an app calls |
| `Bootloader/` | Limine's configuration, and the device trees of the watch and of its benches |
| `tools/WasmValidator/` | validates a module with the kernel's engine, where the kernel is built |
| `tests/` | the benches that run on Linux |
| `scripts/` | the build, the two virtual machines, the screen driver, the script that draws the skin, the one that builds the apps, the one that publishes them |
| `global.json` | the Cosmos version everything builds against, and the NetWasm version the apps are compiled with |
| `../Aura.UI` | the UI kit, in a repository of its own: the touch components are under its `src/Aura.UI/Touch/`, and what reads and shows the apps' screens under `src/Aura.UI/Screens/` |

[The parts](app-architecture.md#the-parts) has the files an app goes through, from its sources to the kernel.
