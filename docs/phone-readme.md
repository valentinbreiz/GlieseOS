![The sky around the star 51 Pegasi](docs/images/51-pegasi.jpg)<br>
<sub>The sky around the star 51 Pegasi. Credit: [ESO/Digitized Sky Survey 2](https://www.eso.org/public/images/eso1517c/)</sub>

# PegasiOS

A phone operating system written in C# on [Cosmos](https://github.com/CosmosOS/Cosmos) gen3. The first target is the [PinePhone Beta Edition with Convergence Package](docs/pinephone.md).

PegasiOS is at its first steps: a kernel that boots in a virtual machine shaped like the phone and runs a small touch shell, whose apps are WebAssembly modules. It comes with three, About, Settings and a Store, and the Store installs the others from an online repository: a file manager, a text editor, a game and a task manager. It does not run on a real PinePhone yet.

<p align="center">
  <img src="docs/images/pegasios-in-qemu.png" alt="PegasiOS in the PinePhone virtual machine" width="640"><br>
  <sub>PegasiOS in the PinePhone virtual machine: the home screen on the phone's panel, and the boot log on the firmware's framebuffer.</sub>
</p>

## What works

- The kernel builds for ARM64 against Cosmos 3.0.109 from nuget.org, and boots in QEMU on a machine with the phone's CPU model, memory, panel size and storage size.
- A touch shell on the 720x1440 panel, built on [Aura.UI](https://github.com/aura-systems/Aura.UI) and drawn from a skin: [The shell](docs/shell.md).
- Apps that come as packages: a layout the system draws, and code in C# compiled to WebAssembly, which reaches only the interfaces of the system its manifest names: [How an app runs](docs/app-architecture.md).
- A storage on the phone's disk and a Store that installs apps over https: [The storage](docs/app-architecture.md#the-storage), [Packages and the Store](docs/app-architecture.md#packages-and-the-store).

## Build and run

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download), the Cosmos tools (`dotnet tool install -g Cosmos.Tools`, then `cosmos install`) and the [Aura.UI](https://github.com/aura-systems/Aura.UI) repository cloned next to this one. PegasiOS is in the folder `phone/` of the [GlieseOS](../README.md) repository, and is built from there:

```bash
git clone https://github.com/aura-systems/Aura.UI
git clone https://github.com/valentinbreiz/GlieseOS
cd GlieseOS/phone
make build    # output-arm64/PegasiOS.iso
make run      # build, then boot it in a QEMU window
make shot     # build, boot without a window, save the screen to out/home.png
```

[Building and running](docs/development.md) has the rest: the other targets, the virtual machine, how a change is checked without a window, and where things are in the tree.

## Apps

- [About](apps/About/README.md): what the kernel found of the machine, and how the network is set
- [Settings](apps/Settings/README.md): the accent color, Start, the time zone and the clock, and the network's address
- [Store](apps/Store/README.md): installs the other apps from an online repository
- [Text Editor](apps/TextEditor/README.md): writes and changes the texts of the storage, and opens the one tapped in Files
- [Cosmic Inw4ders](apps/CosmicInw4ders/README.md): a game for the WASM-4 console, as its author built it
- [panelpon4](apps/PanelPon4/README.md): a Panel de Pon game for the same console
- [Task Manager](apps/TaskManager/README.md): the processes, the CPU and the memory
- [Files](apps/Files/README.md): the folders and the files of the phone's storage

The first three come with the phone, and the Store installs the five others.

## Documentation

- [The PinePhone](docs/pinephone.md): the phone's specifications, what the virtual machine reproduces of them, and what the real device still needs
- [Building and running](docs/development.md): the requirements, the build, the virtual machine, checking a change, and the tree
- [The shell](docs/shell.md): its components, its font and its skin
- [How an app runs](docs/app-architecture.md): a package from its sources to a tap on one of its buttons, its limits and what they cost
- [Writing an app in C#](docs/writing-an-app.md): one built from an empty folder, then what the code has to work with

## License

BSD 3-Clause, see [LICENSE](LICENSE).

The banner and the home screen's wallpaper (`src/PegasiOS/Resources/51-pegasi.png`) are crops of an [ESO image](https://www.eso.org/public/images/eso1517c/), credit ESO/Digitized Sky Survey 2, under [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/). The About app shows the credit.

The phone's font (`src/PegasiOS/Resources/Fonts/OpenSans-Regular.ttf`) is Open Sans Regular 3.003, copyright 2020 The Open Sans Project Authors, under the [SIL Open Font License 1.1](src/PegasiOS/Resources/Fonts/OFL.txt). It is the file of [googlefonts/opensans](https://github.com/googlefonts/opensans) as published there (`fonts/ttf/`, commit `bd7e376`), and the kernel embeds the license with it.

The console's drawing code and its font are ported from [WASM-4](https://github.com/aduros/wasm4), which is under the ISC license: [src/PegasiOS/Wasm4/LICENSE.md](src/PegasiOS/Wasm4/LICENSE.md) has the notice. The two games' cartridges come from the folder of the same repository that holds the games wasm4.org plays, whose cartridges are under the [Creative Commons Attribution-NonCommercial-ShareAlike 4.0](https://creativecommons.org/licenses/by-nc-sa/4.0/) license: [apps/CosmicInw4ders/LICENSE.md](apps/CosmicInw4ders/LICENSE.md) and [apps/PanelPon4/LICENSE.md](apps/PanelPon4/LICENSE.md) have where each file is from and its notice. The kernel links [WACS](https://github.com/kelnishi/WACS), under the Apache-2.0 license, from nuget.org.

The kernel also links [Cosmos.Network.Http](https://github.com/CosmosOS/Cosmos.Network.Http), under the BSD 3-Clause license, from nuget.org: a port of .NET nanoFramework's System.Net.Http, which is under the MIT license, with Mozilla's root certificates in it, under the Mozilla Public License 2.0. It brings [BouncyCastle.Cryptography](https://github.com/bcgit/bc-csharp), under the MIT license. `THIRD-PARTY-NOTICES.txt`, in the Cosmos.Network.Http package, has their notices.

An app's module carries parts of [NetWasm](https://github.com/zion-sati/netwasm)'s runtime, under the MIT license, of its collector, under the Apache-2.0 license, and of the libraries that runtime is built on (musl, LLVM's compiler-rt, Emscripten): [src/PegasiOS/Resources/Apps/NOTICES.txt](src/PegasiOS/Resources/Apps/NOTICES.txt) has their notices, and so has each package that is published. NetWasm's compiler is not in this repository: `make apps` fetches it, and it has a license of its own, which [Writing an app in C#](docs/writing-an-app.md#what-you-need) tells of.
