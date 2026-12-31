# GlieseOS

A watch and phone operating system written in C#, made with [Cosmos](https://github.com/CosmosOS/Cosmos) and [Aura.UI](https://github.com/aura-systems/Aura.UI). It runs on the Pixel Watch 3, and its first phone is to be the Fairphone (Gen. 6+): the phone's side runs in a virtual machine so far.

https://github.com/user-attachments/assets/8584ebbb-62d6-49ec-b24a-c1fa0925c170

It is one kernel, and one image starts on both. It looks at the machine it is on and shows the watch's interface or the phone's. Under them the apps, the settings, the storage and the network are the same code.

<p align="center">
  <img src="docs/images/watch-and-phone.png" width="860" alt="The watch's face, its apps and a timer, and beside them the phone's home screen, its settings and its stopwatch, all from the same image">
</p>

## Apps

| App | What it does | Watch | Phone |
|---|---|---|---|
| [About](apps/About/README.md) | what the kernel found of the machine, the battery and the network | yes | yes |
| [Settings](apps/Settings/README.md) | the accent color, the wallpaper, the time, the WiFi network, the network's address | yes | yes |
| [Store](apps/Store/README.md) | installs the apps below from an online repository | yes | yes |
| [Clock](apps/Clock/README.md) | alarms, a timer, a stopwatch and a world clock | yes | yes |
| [Notifications](apps/Notifications/README.md) | the notifications of the phone paired over Bluetooth | yes | no Bluetooth there yet |
| [Files](apps/Files/README.md) | the folders and the files of the storage | yes | yes |
| [Task Manager](apps/TaskManager/README.md) | the processes, the CPU and the memory | yes | yes |
| [Text Editor](apps/TextEditor/README.md) | texts | reads them | yes |
| [Cosmic Inw4ders](apps/CosmicInw4ders/README.md), [panelpon4](apps/PanelPon4/README.md) | games for the WASM-4 console | no | yes |

An app is a layout the system draws for the panel it is on, and code in C# compiled to WebAssembly, which reaches only the interfaces its manifest names: [How an app runs](docs/app-architecture.md), [Writing an app in C#](docs/writing-an-app.md).

## Build and run

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download), the Cosmos tools (`dotnet tool install -g Cosmos.Tools`, then `cosmos install`) and the Aura.UI repository cloned next to this one:

```bash
git clone https://github.com/aura-systems/Aura.UI
git clone https://github.com/valentinbreiz/GlieseOS
cd GlieseOS
make build        # output-arm64/GlieseOS.iso
make run          # build, then open it as a phone in QEMU
make run-watch    # build, then open it as a watch
```

[Building and running](docs/development.md) has the rest: the virtual machines, how a change is checked without a window, and where things are in the tree.

## The Pixel Watch 3

The drivers were tried on one watch, of 41 mm, but for the crown's. They are written on Cosmos's driver kit, and also run against models of the hardware, on Linux and in a virtual machine.

- [Touchscreen](docs/touch.md): the I2C bus of the SW5100 and the touch controller on it, which Cosmos takes as a pointer.
- [Crown](docs/crown.md): it scrolls, and picks a time.
- [Vibrator](docs/vibrator.md): for what rings, what scrolls, and a crown that is held.
- [WiFi](docs/wifi.md): the SD controller, the chip and its firmware. The watch joined a WPA2 network and got its address there. The network is chosen in Settings, or told to the build. The firmware is Broadcom's and is not in this repository.
- [Bluetooth](docs/bluetooth.md): a phone finds the watch, is paired by a code, and sends its notifications with Gadgetbridge. The watch shows them over its face.
- [Battery](docs/battery.md): how full it is, on the face, and the details in About.

The kernel has no driver for the watch's storage yet: what is installed or set there lasts until it restarts.

### Boot chain

1. Android bootloader -> mu UEFI firmware (`mu_seluna_platforms`)
2. UEFI firmware -> Limine (`BOOTAA64.EFI`), which it finds on the EFI partition
3. Limine -> `GlieseOS.elf`, which it loads from the same partition

Use the UEFI image from the [mu_seluna_platforms](https://github.com/valentinbreiz/mu_seluna_platforms/tree/limine-boot-fixes) custom fork.

### Install it

You need:

- `adb` and `fastboot`
- the UEFI image for your watch: **Selene** for the Pixel Watch 3 41mm, **Luna** for the 45mm
- the [Limine](https://github.com/limine-bootloader/limine) bootloader (`BOOTAA64.EFI`)
- the charging cradle that came with the watch, for USB

Unlock the bootloader, once:

```bash
# On the watch: Settings > About > tap Build Number 7 times
# Then: Settings > For Developers > Enable ADB Debugging + Enable OEM Unlock
adb reboot bootloader
fastboot flashing unlock
```

> **Note:** `fastboot flashing unlock` will **wipe the watch**. It reboots into a fastboot menu: press the digital crown to select **Start**, go through the initial setup, enable ADB USB Debugging again, then run `adb reboot bootloader`.

Build the kernel with `dotnet build -r linux-arm64`, which leaves the serial log and PCI off, as a real watch needs it. The kernel is `bin/Debug/net10.0/linux-arm64/GlieseOS.elf`. Flash `bootpkg.bin` to the inactive modem slot, boot the UEFI image, then copy to the EFI partition Limine, the kernel, and [the watch's device tree with the `limine.conf` that names it](docs/touch.md).

## The Fairphone

The phone GlieseOS targets is the Fairphone (Gen. 6+). It does not run on a real one yet, only in a virtual machine, whose panel and memory are smaller than the phone's: [The Fairphone](docs/fairphone.md) has the hardware, how a kernel can be started on it and what is missing.

## License

GlieseOS is under the [BSD 3-Clause License](LICENSE).

The font (`Resources/Fonts/OpenSans-Regular.ttf`) is Open Sans Regular 3.003, copyright 2020 The Open Sans Project Authors, under the [SIL Open Font License 1.1](Resources/Fonts/OFL.txt). It is the file of [googlefonts/opensans](https://github.com/googlefonts/opensans) as published there (`fonts/ttf/`, commit `bd7e376`), and the kernel embeds the license with it.

The wallpapers (`Resources/51-pegasi.png`, `Resources/51-pegasi-watch.png`) are crops of an [ESO image](https://www.eso.org/public/images/eso1517c/), credit ESO/Digitized Sky Survey 2, under [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/). About shows the credit.

The fractals (`src/Fractals/`) are those of [Beautiful Fractals](https://github.com/alex-titarenko/beautifulfractals), copyright 2015 Alex Titarenko, under the [MIT license](Resources/Fractals/LICENSE.md): the figures of its `BeautifulFractals.Core/Fractals/` and the list of its `BeautifulFractals/Fractals.xml` as that repository has them at commit `b27b02d`, written again to be drawn a little at a time. The kernel embeds the license with them.

The game console's drawing code and its font are ported from [WASM-4](https://github.com/aduros/wasm4), which is under the ISC license: [src/Wasm4/LICENSE.md](src/Wasm4/LICENSE.md) has the notice. The two games' cartridges come from the folder of the same repository that holds the games wasm4.org plays, whose cartridges are under the [Creative Commons Attribution-NonCommercial-ShareAlike 4.0](https://creativecommons.org/licenses/by-nc-sa/4.0/) license: [apps/CosmicInw4ders/LICENSE.md](apps/CosmicInw4ders/LICENSE.md) and [apps/PanelPon4/LICENSE.md](apps/PanelPon4/LICENSE.md) have where each file is from and its notice.

The kernel links, from nuget.org, [WACS](https://github.com/kelnishi/WACS), under the Apache-2.0 license, and [Cosmos.Network.Http](https://github.com/CosmosOS/Cosmos.Network.Http), under the BSD 3-Clause license: a port of .NET nanoFramework's System.Net.Http, which is under the MIT license, with Mozilla's root certificates in it, under the Mozilla Public License 2.0. It brings [BouncyCastle.Cryptography](https://github.com/bcgit/bc-csharp) for TLS, under the MIT license. `THIRD-PARTY-NOTICES.txt`, in the Cosmos.Network.Http package, has their notices.

An app's module carries parts of [NetWasm](https://github.com/zion-sati/netwasm)'s runtime, under the MIT license, of its collector, under the Apache-2.0 license, and of the libraries that runtime is built on (musl, LLVM's compiler-rt, Emscripten): [Resources/Apps/NOTICES.txt](Resources/Apps/NOTICES.txt) has their notices, and so has each package that is published. NetWasm's compiler is not in this repository: `make apps` fetches it, and it has a license of its own, which [Writing an app in C#](docs/writing-an-app.md#what-you-need) tells of.
