# Touchscreen

The Pixel Watch 3's touch controller has drivers in the kernel, written on the driver kit of [Cosmos](https://github.com/CosmosOS/Cosmos). With them the finger is the pointer: the first finger on the panel moves it, and it presses while it touches.

They read the finger on a Pixel Watch 3 of 41 mm, the one watch they were tried on. They were written from the watch's own kernel sources and are also run against a model of its hardware, on Linux and in a virtual machine. The model was written from the same documents, so it shows that the drivers hold together, not that a watch answers the way the model does: the first run on the watch stopped on a clock the model had wrong.

<p align="center">
  <img src="images/touch-bench.png" width="860" alt="The bench in a virtual machine: the face, a scripted finger pressing its middle, and the list of the apps that the tap opened">
</p>

## The hardware

| Part | On the Pixel Watch 3 |
|---|---|
| Touch controller | Novatek NT38350, inside the panel. It runs a firmware of its own: nothing is loaded into it, and it has no reset line |
| Bus | I2C, on serial engine 1 of the SW5100's first QUP wrapper, registers at `0x04A84000` |
| Bus pins | GPIO 10 (data) and GPIO 11 (clock) |
| Addresses on the bus | `0x62` for the chip's commands, `0x01` for its firmware |
| Clocks | five of the SoC's clock controller (GCC, at `0x01400000`): the wrapper's two bus clocks, its two core clocks, the engine's own |
| Range | 0 to 408 each way, read from the firmware |

A report is 17 bytes read from the firmware: six for each of two fingers, with a number, a state and a position of twelve bits each way.

## The drivers

Everything is under `src/Drivers`. The drivers bind one under the other, each to a node the one above it published:

```
synthetic:pixel-watch-3     PixelWatch3Driver   the machine: publishes its devices
  platform:i2c@4a84000      GeniI2cDriver       the I2C bus: clocks, pins, serial engine
    i2c:4a84000-62          Nt38350Driver       the touch controller: publishes a pointer
    i2c:4a84000-75          Pat9126Driver       the sensor of the crown (crown.md)
  platform:i2c@4a80000      GeniI2cDriver       the second I2C bus, on an engine of its own
    i2c:4a80000-43          Cs40l26Driver       the chip of the vibrator (vibrator.md)
  platform:serial@4a94000   GeniUartDriver      a serial line, on an engine of its own
    platform:bluetooth@4a94000  Bcm4381BluetoothDriver  the Bluetooth chip (bluetooth.md)
```

| Folder | What is in it |
|---|---|
| `Machine/` | Which machine this is, read from the device tree, and the description of the watch: the addresses above, as nodes |
| `Qualcomm/` | The SW5100's side: its clock votes, its pins, and an I2C master and a UART on a serial engine in FIFO mode |
| `I2c/` | What Cosmos's kit has no word for yet: an I2C device's identity, a match on it, and the bus as its driver sees it |
| `Touch/` | The NT38350's protocol, the touchscreen as a pointer, and where the pointer goes on the screen |
| `Bench/` | Models of the hardware and a scripted finger, only in a bench build |

Three things are the way they are because of Cosmos:

- **The machine is a synthetic node.** A kernel cannot publish a platform node, and Cosmos 3.0.109 publishes none from a device tree besides a PCI host and virtio devices. So the kernel publishes one synthetic node for the watch, and the watch's devices are its children. The day Cosmos publishes a tree's nodes, the tree replaces `PixelWatch3Driver` and the two drivers under it stay as they are.
- **Nothing waits for an interrupt.** The drivers were written on Cosmos 3.0.105, which gets no timer interrupt on the watch's interrupt controller (a GICv3 with no ITS): a diagnostics build counted none on the watch, and in a virtual machine with that controller the kernel started no thread. Cosmos sets that controller up since 3.0.106, and the drivers were left as they are. So a transfer reads the engine's status until the command is done, and the reports are read at a steady pace: by the kit's worker when the kernel has one, by the kernel's own loop when it has none. Time comes from the processor's counter, which needs no interrupt.
- **The pointer is placed by hand.** The kit of 3.0.109 takes an absolute position from a driver and applies its buttons only. Until a release scales the position to the screen, `PointerPlacement` sets it, before the button is reported.

The I2C master was written to do nothing the watch does not forgive: it does not read a register of the engine before the engine's bus clocks are voted for and either run or are gated by the hardware, which starts them with the access, never takes back a clock vote, and stays off the pins that belong to the secure world.

## Only on the watch

The drivers start only when the device tree the bootloader hands over says the machine is a Pixel Watch 3. Anywhere else, a virtual machine included, nothing is published and no register is touched: the mouse stays the pointer.

The kernel must also be built for a device, with `dotnet build -r linux-arm64` and not `scripts/build.sh`, which is for a virtual machine. That one writes a serial log at an address of QEMU's, and has PCI. The watch has none, but the ACPI tables of its UEFI say it has two buses, at `0x60000000` and `0x60100000`: there the watch has memory of its secure world, and the kernel would look for devices in it.

So on the watch Limine must be given a device tree. `Bootloader/trees/pixel-watch-3.dtb` is one. It names the machine, its interrupt controller and its timer. It goes beside the kernel, with one more line in the entry of `limine.conf`:

```
/GlieseOS
    protocol: limine
    path: boot():/boot/GlieseOS.elf
    dtb_path: boot():/boot/pixel-watch-3.dtb
```

Cosmos needs that tree on the watch too. It reads the interrupt controller and the timer's line in it, which the watch's UEFI gives wrong. Without a tree it also looks for virtio devices where a virtual machine has them, and the watch stopped there on 3.0.105.

`dtc -I dts -O dtb` rebuilds a tree from the `.dts` beside it.

## Trying them

**On Linux.** `tests/TouchBench` compiles the files that talk to hardware and runs them against the models, about two hundred checks: the bus coming up from what a firmware may leave, clocks that do not start, transfers of every length through FIFOs of several depths, every way a transfer goes wrong, reports with one finger, two, none, a gesture.

```bash
cd tests/TouchBench
dotnet run
```

**In a virtual machine.** A bench build has the models in the kernel, in the place of the registers:

```bash
dotnet build -r linux-arm64 -p:TouchBench=true -p:CosmosEnableUART=true
```

Started with `Bootloader/trees/touch-bench.dtb` as its device tree, it runs the drivers, the pointer and the shell as on the watch. A scripted finger taps the middle of the panel, which opens the list of the apps, drags across it, then turns the crown, holds it and has a timer ring. Then a [phone](bluetooth.md) comes to be paired and sends notifications, which the finger dismisses and reads, then it turns Bluetooth off and on in Settings and has the phone forgotten. Last it restarts the machine with [Fastboot](shell.md#fastboot) of the power menu. The serial log says each step.

**On a watch.** A kernel built with `-p:NetworkDiagnostics=true` says what the drivers found on the watch's network, once it is on one: [the report](wifi.md#the-report) gives the devices and why one has no driver, the controller's firmware and range, where the finger is, how many reports were read and lost, and the stages the drivers went through as they started. If the watch stops while the drivers start, the last line on the panel is the stage it stopped at.

## Where the facts come from

The registers, their bits and the controller's protocol were read in the kernel sources Google publishes for the watch (`android-msm-seluna-5.15`), which are under the GPL. They were read for the facts; no code of theirs is in this repository.
