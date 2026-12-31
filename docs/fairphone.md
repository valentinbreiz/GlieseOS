# The Fairphone (Gen. 6+)

The phone GlieseOS targets first. It has not started on one yet: what this page says of the phone was read, on 31 December 2026, in the pages listed [at the end](#where-the-facts-come-from), and nothing was measured on a phone.

Most of the wiring comes from the device tree Linux has for the Fairphone (Gen. 6). Fairphone lists the processor, the memory and the colors as the only differences between that phone and the Gen. 6+, and the Nura wiki says that one system image runs on both. A Gen. 6+ still has to confirm it.

## Specifications

| | |
|---|---|
| Body | 156.57 x 73.28 x 9.6 mm, 193 g, IP55 |
| Display | 6.31 inch LTPO AMOLED, 1116x2484, 20:9, 431 ppi, 10 to 120 Hz, 2 to 1400 nits |
| Touch | 10 fingers, read 240 times a second |
| Chipset | Qualcomm Snapdragon 7s Gen 4 (SM7635-AC), 4 nm. Linux calls it `milos`, Android `volcano`, both names shared with the Gen. 6's Snapdragon 7s Gen 3 |
| CPU | 64-bit, eight cores: one Cortex-A720 at 2.7 GHz, three at 2.4 GHz, four Cortex-A520 at 1.8 GHz |
| GPU | Adreno 810 |
| Memory | 12 GB LPDDR5 |
| Storage | 256 GB UFS 3.1, microSD slot (up to 2 TB) |
| Main camera | 50 MP, f/1.88, 1/1.56", optical stabilization |
| Ultra-wide camera | 13 MP, f/2.2, 1/3.06" |
| Selfie camera | 32 MP, f/2.0, 1/3.44" |
| Sound | two loudspeakers, no 3.5 mm jack |
| Modem | 5G below 6 GHz, 4G, 3G, 2G, with one Nano-SIM and one eSIM |
| WLAN | Wi-Fi 6E, 2.4, 5 and 6 GHz, 2x2 |
| Bluetooth | 5.4 |
| NFC | yes |
| GNSS | GPS, GLONASS, Galileo, BeiDou |
| USB | Type-C, USB 2.0, host |
| Sensors | fingerprint (in the power button), accelerometer, gyroscope, compass, barometer, proximity, ambient light, Hall |
| Actuator | vibration motor (LRA) |
| Side switch | read by the software, it cuts nothing by itself |
| Battery | removable Li-ion, 4415 mAh, 17.26 Wh |
| Charging | USB Type-C, 27 W with peaks of 30 W, USB PD and Quick Charge, no wireless charging |
| Released | August 2026, with Android 16 |

Fairphone's support page gives 2.5 GHz for the fastest core. It describes both phones at once, and that is the Gen. 6's.

## Components

What a driver has to talk to. An address on the SoC is where the registers start.

| Part | Model | Where |
|---|---|---|
| Panel | BOE BJ631JHM-T71-D900, with a Novatek NT37705 | MIPI DSI, four lanes, compressed (DSC), in command mode. Reset on GPIO 12 |
| Touchscreen | ESWIN EPH8621 | SPI at `0x00A80000`, mode 3, 2 MHz. Interrupt on GPIO 19, reset on GPIO 20 |
| Power chips | PM7550, PM8550VS, PMR735B, PMK7635, PMIV0108 | SPMI at `0x0C400000`. Their supplies are asked of another processor (RPMh, `0x17A00000`) |
| Power button, volume down | PMK7635 | SPMI |
| Volume up | | GPIO 6 of the PM7550 |
| Side switch, Hall sensor | | GPIO 107, GPIO 70 |
| Battery and charger | PMIV0108 | through a firmware on another processor (`pmic-glink`) |
| Internal storage | UFS 3.1 | host controller at `0x01D84000` |
| microSD | | SDHCI at `0x08804000`, card detection on GPIO 65 |
| Wi-Fi and Bluetooth | Qualcomm WCN6755 | Wi-Fi at `0x17110040`, run by a processor of the SoC with a firmware of its own. Bluetooth on the UART at `0x00890000`, enabled by GPIO 53 |
| Modem | in the SoC | a processor of the SoC, with a firmware of its own |
| Vibrator | Awinic AW86938 | I2C at `0x00880000`, address `0x5A`. Interrupt on GPIO 80, reset on GPIO 78 |
| Loudspeakers | two Awinic AW88261 | I2C at `0x00A8C000`, addresses `0x34` and `0x35` |
| Microphones | Qualcomm WCD9378 | SoundWire |
| NFC | Samsung | I2C at `0x00A84000`, address `0x27` |
| Cameras | Sony IMX896 (main), OmniVision OV13B10 (ultra-wide), Samsung S5KKD1 (selfie) | MIPI CSI, set up over I2C |
| Accelerometer and gyroscope | TDK ICM-42631 (the Nura wiki says ICM-42630+) | |
| Magnetometer | QST QMC6308 | |
| Barometer | Goertek SPL07-003 | |
| Ambient light and proximity | SensorTek STK36C61 | |
| Fingerprint | FocalTech FT9362 | SPI on GPIO 8 to 11, which Linux is told to leave alone |
| Serial console | UART at `0x00A94000`, GPIO 25 (TX) and GPIO 26 (RX) | test points of the board: TP4013 (TX), TP4014 (RX), TP4009 (ground) |

## The SoC

What a kernel needs before any driver.

| | |
|---|---|
| Memory | from `0x80000000`. The first 14 MB are the hypervisor's, and other parts belong to the secure world, the modem and the other processors: `reserved-memory` in the device tree lists them |
| Privilege | the kernel starts at EL1, under Qualcomm's hypervisor (Gunyah), which keeps EL2. An owner read it on a Gen. 6 |
| Interrupt controller | GICv3: distributor at `0x17100000`, redistributors at `0x17180000`, ITS at `0x17140000` |
| Timer | ARM's generic timer |
| Firmware calls | PSCI, through the secure monitor (`smc`), as on the watch |
| Pins | TLMM at `0x0F100000` |
| Clocks | GCC at `0x00100000` |
| Framebuffer | `0xE3940000`, 1116x2484, 32 bits a pixel, 4464 bytes a row: what the bootloader leaves, in the patches that first brought Linux up on the Gen. 6. The tree Linux has now drives the panel itself and no longer names it |

## Starting a kernel on it

The phone's bootloader is Qualcomm's (ABL), and it starts an Android boot image. Limine, which GlieseOS starts from, needs a UEFI firmware, so one has to be put in such an image, as on [the watch](../README.md#boot-chain). Two exist for this SoC, and neither was tried here:

- **U-Boot** has the SoC since 2026: its clocks, its pins and its UFS, sent by Fairphone's Luca Weiss. He tested the serial line, the buttons, USB, UFS and the microSD card on a Gen. 6, and the framebuffer with patches that are not in that series.
- **Mu**, the UEFI the watch uses. Mu-Silicium, which ports it to Snapdragon phones, does not list the SoC. A port to the Nothing Phone (3a), which has the Gen. 6's SoC, is told step by step. It takes Qualcomm's UEFI drivers from the phone's own firmware.

### The bootloader

Unlocking it wipes the phone. In Android: **Settings > About phone**, tap **Build number** seven times, then **System > Developer options**, turn on **OEM unlocking** and **USB debugging**. The first asks a server of Fairphone's, so the phone has to be online. Then:

```bash
adb reboot bootloader
fastboot flashing unlock
```

Volume down and power, held from off, start fastboot too.

> **Warning:** read these before sending anything to the phone. They come from people who put Linux on the Gen. 6.
>
> - **Do not use `fastboot flash boot`.** The bootloader then erases `modemst1` and `modemst2`, the modem's own data, and the phone has no mobile network until they are restored. `fastboot boot <image>` starts an image from memory and writes nothing.
> - **Keep the `boot` partition of the active slot whole.** The bootloader checks it even for `fastboot boot`, and marks the slot as unbootable when its signature block is gone. `fastboot set_active <slot>` takes the mark away.
> - **The phone's `dtbo` is applied to any device tree it is given.** Linux's own tree hangs on the logo with it. The Linux ports erase `dtbo`, and Android does not start without it.
> - **Do not lock the bootloader again** with a system that is not signed for the phone: it may not start any more.

## The virtual machine

`scripts/run-pinephone.sh` boots GlieseOS in QEMU, on the generic ARM64 `virt` machine: QEMU has none for a Snapdragon phone. Its size is still the one of the PinePhone, which GlieseOS aimed at before the Fairphone. It has one thing the kernel cannot use on the phone yet: a network.

| Fairphone (Gen. 6+) | Virtual machine |
|---|---|
| 4 Cortex-A720 and 4 Cortex-A520 cores | `-cpu cortex-a53 -smp 4`: QEMU 10.2.2 has neither of the phone's |
| 12 GB of RAM | `-m 3072M`, the most QEMU takes with `highmem=off`, which [Cosmos needs](development.md#the-watch) |
| 1116x2484 panel | virtio-gpu, `xres=720,yres=1440` |
| ESWIN touchscreen | virtio mouse: the pointer is the finger, a click is a tap |
| 256 GB of UFS | `emmc.img`, a 32 GB sparse image on virtio-blk, blank until the Store or Files sets it up |
| serial console on the board's test points | PL011 UART on stdio |
| Qualcomm's bootloader | EDK2 UEFI firmware, Limine, ACPI |
| Wi-Fi, modem | no radio: a virtio-net device behind QEMU's own NAT, which the Store reaches the online repository of apps through. `--offline` boots without it |
| Bluetooth, cameras, sensors, battery | absent |

<p align="center">
  <img src="images/about-app.png" alt="About running in GlieseOS" width="320"><br>
  <sub>About, in the phone's virtual machine: what the kernel found of the machine, and how its network is set.</sub>
</p>

What the About app reports on this VM (Cosmos 3.0.109):

- Display: `720x1440 virtio-gpu`.
- CPU: one core online. Cosmos 3.0.109 counts a single CPU on ARM64 (`ARM64PlatformInitializer.GetCpuCount` returns 1), so the three others are never started.
- Memory: 2776 MB. Cosmos's page allocator takes the largest usable region of the memory map, not all of the 3072 MB.
- Storage: `vblk0`, 32 GB.
- Touch: `virtio-mouse`. Cosmos's pointer manager takes the buttons of an absolute device and not its position (`MouseManager.HandleAbsolute`), so a tablet or a touch device would not move the pointer: the VM uses a relative mouse.
- Network: `virtio-net`, with the hardware address QEMU gives its device, `52:54:00:12:34:56`, and what QEMU's own DHCP server leases it: the IP address `10.0.2.15`, the subnet mask `255.255.255.0`, the gateway `10.0.2.2` and the DNS server `10.0.2.3`. The kernel asks for that lease as soon as it starts. With `--offline` the six rows read `none`.

## What the real phone needs

None of this is started. The VM proves the kernel, the shell and its components, not the hardware. The watch's SoC is Qualcomm's too, so some of its drivers in `src/Drivers` are a start. Running on a Fairphone needs at least:

- a boot path: one of the two UEFI above, then Limine with a device tree that names the phone;
- the phone among the machines the kernel knows: `src/Drivers/Machine` has the watch only, and `src/Hardware/DeviceForms.cs` takes any machine known by its device tree for a watch;
- the display. A panel in command mode shows what the display engine sends it, and does not read the framebuffer by itself: whether what the kernel draws there reaches the panel depends on how the bootloader and the UEFI leave the engine. The brightness, and turning the panel off, need a driver for the engine (`0x0AE00000`) and the panel;
- a shell for 1116x2484. With the VM's panel set to that size it starts and opens an app, but the wallpaper, a picture of 720x1440, covers the middle only, and every size is in pixels: a tile's icon of 128 pixels, 12 mm wide on the PinePhone, would be 7.5 mm here;
- an SPI driver and the EPH8621 on top of it. The bus is a serial engine (GENI) like those of the watch's I2C and UART drivers. The controller sends a header of three bytes, then at least eight for each finger, with x counted from the right. Its two supplies, L9B (1.8 V) and L22B (3.2 V) of the PM7550, are asked through RPMh, which the kernel has no driver for;
- a serial log on the phone's UART: the watch has a driver for that kind of engine, while Cosmos writes its log to a PL011;
- storage: a UFS driver, or the microSD card. The watch's driver for Qualcomm's SDHCI talks to its Wi-Fi chip and reads no card;
- the power button, which [the shell opens a menu for](shell.md#restart-and-shut-down) once it is held. The watch's SPMI driver knows the arbiter from version 5 up to 7, not included, and the phone's version was not found;
- the battery level, which is asked of a firmware on another processor and not read in a power chip as on the watch;
- the call its firmware restarts and turns off with: it is the watch's, which `src/Hardware/MachinePower.cs` makes on the watch only;
- a network: the WCN6755 for Wi-Fi, or the modem. Each starts with a firmware given to a processor of the SoC, which the watch's Wi-Fi driver does not do. Without a network the Store has no repository to read, and the phone has About, Settings and the Store for apps.

## Where the facts come from

- The phone: Fairphone's [page of the Gen. 6+](https://www.fairphone.com/the-fairphone-gen-6-plus) and its [technical specifications](https://support.fairphone.com/hc/en-us/articles/38046290703122-Technical-specifications-for-The-Fairphone-Gen-6-and-Gen-6), the [LineageOS wiki](https://wiki.lineageos.org/devices/FP6/variant2/) for the chipset's number and the release date, [9to5Google](https://9to5google.com/2026/08/18/fairphone-gen-6-plus-us-launch-price-specs) for the Android it came with.
- The wiring and the addresses: Linux's [device tree of the phone](https://github.com/torvalds/linux/blob/master/arch/arm64/boot/dts/qcom/milos-fairphone-fp6.dts) and [of the SoC](https://github.com/torvalds/linux/blob/master/arch/arm64/boot/dts/qcom/milos.dtsi), and its [driver of the panel](https://github.com/torvalds/linux/blob/master/drivers/gpu/drm/panel/panel-novatek-nt37705.c). The touchscreen's part and its protocol are in [milos-mainline](https://github.com/milos-mainline/linux), and the framebuffer in the [second version of the first patches](https://lists.infradead.org/pipermail/linux-arm-kernel/2025-July/1044712.html).
- The other components and the test points: the [Nura wiki](https://wiki.nura.eco/wiki/Fairphone_(Gen._6)_(fairphone-fp6)) and [fp6-mobian](https://tarathestar.github.io/fp6-mobian/overview.html).
- The bootloader: [Fairphone's guide](https://support.fairphone.com/hc/en-us/articles/10492476238865-How-to-unlock-or-lock-your-Fairphone-s-bootloader), [fp6-mobian](https://tarathestar.github.io/fp6-mobian/components/boot-and-avb.html), [Catcrafts' images](https://forgejo.catcrafts.net/Catcrafts/fp6-img) and, for the privilege level, [Fairphone's forum](https://forum.fairphone.com/t/fairphone-gen-6-6-can-the-kernel-start-at-el2-kvm-mode-instead-of-gunyah/135155).
- UEFI: [the patches of U-Boot](https://lists.u-boot-project.org/pipermail/u-boot/2026-March/612631.html), [Mu-Silicium](https://github.com/Project-Silicium/Mu-Silicium) and [the port to the Nothing Phone (3a)](https://squadri.me/posts/asteroids-woa-2-uefi-project/).
- Fairphone's own kernel sources, which nothing here was taken from: [code.fairphone.com](https://code.fairphone.com/projects/fairphone-gen-6/kernel.html).

Linux's sources were read for the facts; no code of theirs is in this repository.
