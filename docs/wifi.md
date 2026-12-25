# WiFi

The Pixel Watch 3's WiFi chip has the first of its drivers in the kernel, written on the driver kit of [Cosmos](https://github.com/CosmosOS/Cosmos). They bring up the SD controller the chip is soldered on, find the chip as an SDIO card and read what it is. **The watch joins no network yet**: the chip needs a firmware loaded into it at each start, and nothing here loads one.

They found the chip on a Pixel Watch 3 of 41 mm, the one watch they were tried on. Like the [touch drivers](touch.md), they were written from the watch's own kernel sources and are also run against a model of its hardware, on Linux and in a virtual machine. The model now starts from what that watch read, and the drivers must name there, figure for figure, the stages they named on the watch.

## The hardware

| Part | On the Pixel Watch 3 |
|---|---|
| WiFi chip | Broadcom (now Synaptics) 4381, with Bluetooth beside it on a UART. Its first register reads `0x10214381`: revision 1, package 2 |
| Bus | SDIO, on the SW5100's second SD controller, registers at `0x04784000` |
| Bus pins | GPIO 79 (clock), GPIO 78 (command), GPIO 74 to 77 (data) |
| Chip pins | GPIO 33 turns the chip on, GPIO 42 wakes it, GPIO 8 is the line it wakes the processor with |
| Clocks | two of the SoC's clock controller (GCC, at `0x01400000`): the controller's bus clock, and its core clock, which is also the card's. Both are off when the kernel starts |
| Power | the chip's 1.8 V comes from a regulator only the SoC's power processor can switch. It is on when the kernel starts |

The chip is a card with two functions. Function 1 is a window on the chip's own bus: three registers say where the window is, and the chip's first register, at `0x18000000`, holds its number.

## The drivers

They are under `src/Drivers`, beside the touch ones, and bind the same way, each to a node the one above it published:

```
synthetic:pixel-watch-3        PixelWatch3Driver   the machine: publishes its devices
  platform:sdhci@4784000       SdhciMsmDriver      the SD controller: clocks, pins, power, the card
    sdio:4784000-02d0:4381     Bcm4381Driver       the chip behind the card: what it is
```

| Folder | What is in it |
|---|---|
| `Qualcomm/` | The SD controller's two clocks, the SW5100's pins, and the controller itself: a standard SD host controller with Qualcomm's registers beside it |
| `Sdio/` | An SDIO card: found, given its address, selected, then read and written a register at a time. Also what Cosmos's kit has no word for yet, a card's identity and a match on its maker |
| `Wifi/` | The 4381 as far as it goes with no firmware: its clock asked for, its window set, its number read |
| `Bench/` | Models of the clocks, the pins, the controller and the chip, only in a bench build |

What they do, in the order they do it, which is the point: a register of a controller whose bus clock is off stops the machine.

1. **Clocks.** The controller's bus clock is turned on and waited for, the core clock's generator is set to 400 kHz from the crystal, then the core clock is turned on. The block's reset is never pulsed.
2. **Pins.** The chip is held off, and the six pins of the bus are given to the controller, as the watch's own system sets them.
3. **Controller.** Reset, power on the bus, clock to the card. Powering the bus makes the controller ask for the regulators to be switched and wait for an answer. They are not the kernel's to switch, so the answer is always that it is done.
4. **Chip.** GPIO 33 goes high, and the chip is given 200 ms to start.
5. **Card.** The questions the SDIO specification has for a card, then its revision and who made it.
6. **Chip, behind the card.** Function 1 is turned on, the chip's clock is asked for and waited for, and the first register is read through the window.

Nothing waits for an interrupt: the controller is told to raise none, and its status is read until a command is over. The card is talked to on one data line at 400 kHz, which is all that reading a register needs.

## What the watch read

A diagnostics build writes what the drivers found over the face. On the watch it showed `5 devices bound` (the machine, the touch bus and its controller, the SD controller, the card) and:

```
chip 4381 r1 p2 68
card 02D0:4381 A0FFFF00
cmd 28 lost 0 wake low
irq 0 inline thr 1
```

The chip's number, revision and package; the card's maker and its answer when asked what it is; 28 commands sent and none lost. The last line is about the kernel, not the chip: its timer called back 0 times, the kit has no worker and the kernel one thread.

That last line matters for what comes next. The kernel gets no timer interrupt on the watch, whose interrupt controller is a GICv3 with no ITS, and Cosmos 3.0.105's network stack waits for an address halted until an interrupt. The drivers above need none, but the watch cannot ask for an address until Cosmos gets its interrupts there.

## What is missing

- **The firmware.** The chip runs one, loaded over the bus at each start with its calibration and its regulatory tables. They are proprietary files that ship with Wear OS: they are not in this repository, and the loader is not written.
- **Interrupts**, for the reason above.
- **Joining a network**, and the page of Settings to pick one, which needs a keyboard the watch's screens do not have.

## Trying them

**On Linux.** `tests/WifiBench` compiles the files that talk to hardware and runs them against the models, about 250 checks: the bus coming up from nothing, from what a firmware may leave and from what the watch read, clocks that do not start, a controller that asks nothing, a bus with no chip, cards that answer oddly, commands a card refuses.

```bash
cd tests/WifiBench
dotnet run
```

**In a virtual machine.** A bench build has the models in the kernel, in the place of the registers:

```bash
dotnet build -r linux-arm64 -p:WifiBench=true -p:WifiDiagnostics=true -p:CosmosEnableUART=true
```

Started with `Bootloader/trees/wifi-bench.dtb` as its device tree, it runs the two drivers as on the watch. The serial log says how each node fared, each stage the drivers named and what the models refused.

**On a watch.** `-p:WifiDiagnostics=true` alone makes a kernel for the watch that writes what the drivers found over the face: above the time, the SD controller or the card when it has no driver, and why; under it the figures above, then the stages of the start, the last ones first, three a page. It takes the place of the touch drivers' diagnostics, which `-p:TouchDiagnostics=true` shows.

## Where the facts come from

The registers and their bits were read in the kernel sources Google publishes for the watch (`android-msm-seluna-5.15`) and in the chip's driver there, which are under the GPL. They were read for the facts; no code of theirs is in this repository.
