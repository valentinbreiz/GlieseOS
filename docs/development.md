# Building and running

This page builds PegasiOS, boots it in the PinePhone virtual machine and checks a change without a window, then says where things are in the tree. PegasiOS is in the folder `phone/` of the GlieseOS repository: the commands and the paths of its pages are from that folder. [The PinePhone](pinephone.md) has what the virtual machine reproduces of the phone.

## Requirements

- The [.NET 10 SDK](https://dotnet.microsoft.com/download).
- The Cosmos tools (clang, lld, xorriso, QEMU with the ARM64 firmware): `dotnet tool install -g Cosmos.Tools`, then `cosmos install`.
- The Aura.UI repository cloned next to GlieseOS's, which is `../../Aura.UI` from `phone/`: the kernel builds the UI kit from that clone. A build without it stops with a message that says so.
- To build the apps again (`make apps`), and only for that: the .NET SDK 10.0.303 or later. See [Writing an app in C#](writing-an-app.md#what-you-need).

## Build

```bash
make build    # output-arm64/PegasiOS.iso
make run      # build, then boot it in a QEMU window
make shot     # build, boot without a window, save the screen to out/home.png
make skin     # draw the shell's skin again, after a change to scripts/make-skin.py
make apps     # build the apps' packages again, after a change under apps/
```

The first build installs the Cosmos IL patcher of the pinned version under `.tools/`, so the global tools of the machine are not touched.

Do not build it against an older Cosmos: the collector of the releases before 3.0.101 has a defect that can halt the kernel once a module is loaded. On 3.0.97, opening the game did, each time. [On Cosmos 3.0.109](app-architecture.md#on-cosmos-30109) has what was measured.

## The virtual machine

QEMU opens two windows: the tall one is the phone's panel, the other is the firmware's framebuffer, where the boot log is drawn. Click the panel to give it the mouse, and press Ctrl+Alt+G to take it back. The kernel log is on the terminal.

The mouse stands in for the finger: the pointer is where the finger is, a click is a tap. Escape is Back.

The phone's disk is `emmc.img`, a sparse file of 32 GB in `phone/`. `make run` and `vm-drive.py` create it blank when it is not there, and it keeps what the phone writes: delete it to start from a blank disk again. `--emmc PATH` gives either of them another image, which is how a check starts from a disk it knows.

The virtual machine has a network, behind QEMU's own NAT: the Store reaches the online repository through it. `--offline` boots either of them without one, as the phone itself is today.

## Checking a change

`scripts/vm-drive.py` boots the kernel without a window and plays steps on it (move the finger, tap, type a key, take a screenshot). It is how a change to the shell is checked. The finger starts at the center of the panel and `move` is relative, so this opens the About tile and saves what it shows:

```bash
python3 -I scripts/vm-drive.py --out out sleep=1 move=-248,-272 sleep=0.4 tap sleep=0.8 shot=about
```

The shell and the apps write what they do on the serial line (`[PegasiOS] screen About`, `[TaskManager] end About`), which lands in `out/uart.log`.

## Where things are

| Path | What it holds |
|---|---|
| `src/PegasiOS/` | the kernel: `Kernel.cs`, which runs the shell, and `EmbeddedFiles.cs`, which reads what is under `Resources/` |
| `src/PegasiOS/Shell/` | the phone's interface: `PhoneShell.cs`, its skin and its font, the screens under `Screens/`, the phone's own components under `Components/` (the two bars, a tile, the gamepad, a console's screen) and the elements of a layout that only the phone has under `Layout/` |
| `src/PegasiOS/Apps/` | what an app is to the system: its package, the loaded app, how a value crosses to a module under `Abi/`, and the interfaces a module imports under `Interfaces/` |
| `src/PegasiOS/Storage/`, `Processes/`, `Hardware/` | the phone's volume, its processes, and what the kernel found of the machine |
| `src/PegasiOS/Packages/`, `Network/` | the phone's packages and the repository more come from, and what downloads |
| `src/PegasiOS/Wasm/`, `Wasm4/` | the WebAssembly engine, and the WASM-4 console |
| `src/PegasiOS/Resources/` | the wallpaper, the skin, the font and the built packages of the apps the phone comes with, which the kernel embeds |
| `packages/` | the built packages of the other apps, which the Store installs once they are published |
| `src/PegasiOS.WasmValidator/` | validates a module with the kernel's engine, where the kernel is built |
| `../../Aura.UI` | the UI kit, in a repository of its own: the touch components are under its `src/Aura.UI/Touch/`, and what reads and shows the apps' screens under `src/Aura.UI/Screens/` |
| `apps/` | the sources of the apps that come as packages, each with a README, the game's with its cartridge, and `sdk/`, what their code is compiled with: the system's interfaces in WIT and the classes an app calls |
| `scripts/` | build, the PinePhone virtual machine, the screen driver, the script that draws the skin, the one that builds the apps, the one that publishes them |
| `docs/` | these pages |
| `global.json` | the Cosmos version everything builds against, and the NetWasm version the apps are compiled with |

[The parts](app-architecture.md#the-parts) has the files an app goes through, from its sources to the kernel.
