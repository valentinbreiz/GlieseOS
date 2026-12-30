# GlieseOS

A simple Pixel Watch OS made with [Cosmos](https://github.com/CosmosOS/Cosmos) and [Aura.UI](https://github.com/aura-systems/Aura.UI).

https://github.com/user-attachments/assets/8584ebbb-62d6-49ec-b24a-c1fa0925c170

## Apps

A tap on the watch face shows the watch's apps: Clock (alarms, a timer, a stopwatch and a world clock), About, Settings and the Store, which installs the apps of [PegasiOS](https://github.com/valentinbreiz/PegasiOS) from its online repository, without its games. They run on the watch as they are, drawn for a round panel. [docs/apps.md](docs/apps.md) says how, and how to try them in a virtual machine.

<p align="center">
  <img src="docs/images/watch-apps.png" width="860" alt="The watch face, the list of the apps, About, Settings, the accent colors, Files, its commands and a dialog, each on the round panel">
</p>

## Touchscreen

The watch's touch controller has drivers, written on Cosmos's driver kit: the I2C bus of the SW5100 it sits on, and the controller itself, which Cosmos takes as a pointer. They read the finger on a Pixel Watch 3 of 41 mm, the one watch they were tried on, and run against a model of the watch's hardware on Linux and in a virtual machine. [docs/touch.md](docs/touch.md) says how they are made and how to try them.

## WiFi

The watch's WiFi chip has drivers: the SD controller it is soldered on, the chip as an SDIO card, and the chip's firmware, loaded and started each time the kernel starts. On a Pixel Watch 3 of 41 mm the firmware came up, gave its version and its address, its scan found the access point beside the watch, the watch joined it with WPA2, the exchange of keys done in the kernel, and it got its address there. Settings shows the network and can set the address by hand. The network's name and passphrase are told to the build. The address needs Cosmos 3.0.106 or later: with 3.0.105 this tree does not reach the watch face on the watch. The firmware is Broadcom's and is not in this repository. [docs/wifi.md](docs/wifi.md) says how the drivers are made, what the watch read and what is missing.

## Battery

The watch's power chip has drivers too, which only read: the battery's voltage and current, and what the charger does. The face shows how full the battery is, and About the details. [docs/battery.md](docs/battery.md) says how the percentage is worked out.

## The phone

[phone/](phone/README.md) holds PegasiOS, the phone's system, whose first target is the PinePhone. It is a kernel of its own, with its own build, apps and pages. The rest of this repository is the watch's.

## Boot chain

A concise sequence of what runs and who loads what when deploying and booting GlieseOS:

1. Android bootloader -> mu UEFI firmware (`mu_seluna_platforms`) 

2. UEFI firmware -> Limine (`BOOTAA64.EFI`): the UEFI firmware on the device enumerates the EFI partition and finds `BOOTAA64.EFI` (the Limine EFI binary). The firmware executes that EFI application as the bootloader.

3. Limine -> `GlieseOS.elf`: Limine acts as a UEFI bootloader. It locates `GlieseOS.elf` on the EFI filesystem, loads the ELF image into memory, and transfers control to Cosmos.

---

Use the UEFI image from the [mu_seluna_platforms](https://github.com/valentinbreiz/mu_seluna_platforms/tree/limine-boot-fixes) custom fork.

## Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- The [Cosmos](https://github.com/CosmosOS/Cosmos) tools (`dotnet tool install -g Cosmos.Tools`, then `cosmos install`), at the release `GlieseOS.csproj` names: 3.0.109
- The [Aura.UI](https://github.com/aura-systems/Aura.UI) repository, cloned next to this one as `../Aura.UI`
- `adb` and `fastboot`
- UEFI image for your watch from [mu_seluna_platforms releases](https://github.com/WOA-Project/mu_seluna_platforms/releases/latest)
  - Use **Selene** for the Pixel Watch 3 41mm, **Luna** for the 45mm
- [Limine](https://github.com/limine-bootloader/limine) bootloader (`BOOTAA64.EFI`)
- Pixel Watch 3 **charging cradle** (the one that shipped with the watch — required for USB connectivity)

---

## Build

```bash
git clone https://github.com/aura-systems/Aura.UI
git clone https://github.com/valentinbreiz/GlieseOS
cd GlieseOS
dotnet build -r linux-arm64
```

Output:
- ISO: `bin/Debug/net10.0/linux-arm64/cosmos/GlieseOS.iso`
- Kernel ELF: `bin/Debug/net10.0/linux-arm64/GlieseOS.elf`

---

## Deploy to Pixel Watch 3

### 1. Unlock the bootloader (one-time)

```bash
# On the watch: Settings > About > tap Build Number 7 times
# Then: Settings > For Developers > Enable ADB Debugging + Enable OEM Unlock
adb reboot bootloader
fastboot flashing unlock
```

> **Note:** `fastboot flashing unlock` will **wipe the watch**. The watch will reboot into a fastboot menu showing options like **Start**, Recovery Mode, Reboot Bootloader, Power Off, etc. Press the digital crown to select **Start** and let the watch boot normally. Go through the initial setup, then go back into Settings and re-enable ADB USB Debugging. Once done, run `adb reboot bootloader` again before continuing.

### 2. Run the deploy script

Edit `deploy.sh` and set the two variables at the top:

```bash
UEFI_IMG="/path/to/uefi-selene.img"    # or uefi-luna.img for the 45mm
LIMINE_EFI="/path/to/BOOTAA64.EFI"
```

Then run:

```bash
./deploy.sh
```

The script will build GlieseOS, flash `bootpkg.bin` to the inactive modem slot, boot the UEFI, guide you through mass storage, copy Limine + the kernel to the EFI partition, and boot GlieseOS automatically.

The UEFI will find `BOOTAA64.EFI` (Limine), which loads `GlieseOS.elf` from the EFI partition. The watch face renders via the UEFI GOP framebuffer.

---

## License

GlieseOS is under the [BSD 3-Clause License](LICENSE).

The watch's font (`Resources/Fonts/OpenSans-Regular.ttf`) is Open Sans Regular 3.003, copyright 2020 The Open Sans Project Authors, under the [SIL Open Font License 1.1](Resources/Fonts/OFL.txt). It is the file of [googlefonts/opensans](https://github.com/googlefonts/opensans) as published there (`fonts/ttf/`, commit `bd7e376`), and the kernel embeds the license with it.

The skin (`Resources/Themes/`) and the layouts of the apps (`Resources/Apps/`) are those of [PegasiOS](https://github.com/valentinbreiz/PegasiOS), copyright 2026 valentinbreiz, under the BSD 3-Clause license: the files of `src/PegasiOS/Resources/Themes/` and of `apps/<Name>/<Name>.xml` as that repository has them at commit `b82b3d2`, two of them changed for the watch: in Settings the time and the date can be set or taken from the network, a switch has another label, and the face's wallpaper is chosen there, and About has a card for the battery. `src/Ui/AccentPainter.cs` is its `src/PegasiOS/Shell/AccentPainter.cs`, with an accent given as two colors.

The code that runs the apps (`src/Runtime/`) and the Store (`Resources/Apps/Store/`) are PegasiOS's too, at the same commit. A module carries parts of the libraries it is built with: [Resources/Apps/NOTICES.txt](Resources/Apps/NOTICES.txt) has their notices.

The kernel links, from nuget.org, [WACS](https://github.com/kelnishi/WACS), under the Apache-2.0 license, and [Cosmos.Network.Http](https://github.com/CosmosOS/Cosmos.Network.Http), under the BSD 3-Clause license: a port of .NET nanoFramework's System.Net.Http, which is under the MIT license, with Mozilla's root certificates in it, under the Mozilla Public License 2.0. It brings [BouncyCastle.Cryptography](https://github.com/bcgit/bc-csharp) for TLS, under the MIT license. `THIRD-PARTY-NOTICES.txt`, in the Cosmos.Network.Http package, has their notices.

The fractals the face can show (`src/Fractals/`) are those of [Beautiful Fractals](https://github.com/alex-titarenko/beautifulfractals), copyright 2015 Alex Titarenko, under the [MIT license](Resources/Fractals/LICENSE.md): the figures of its `BeautifulFractals.Core/Fractals/` and the list of its `BeautifulFractals/Fractals.xml` as that repository has them at commit `b27b02d`, written again to be drawn a little at a time. The kernel embeds the license with them.

The picture the face can show (`Resources/51-pegasi.png`) is a crop of an [ESO image](https://www.eso.org/public/images/eso1517c/), credit ESO/Digitized Sky Survey 2, under [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/): PegasiOS's wallpaper, cut to a square and scaled to 456x456. About shows the credit.
