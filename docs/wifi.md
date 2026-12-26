# WiFi

The Pixel Watch 3's WiFi chip has drivers in the kernel, written on the driver kit of [Cosmos](https://github.com/CosmosOS/Cosmos). They bring up the SD controller the chip is soldered on, find the chip as an SDIO card, load its firmware into it, ask the firmware what it is and have it look once for the networks around. **The watch joins no network yet**: nothing asks the firmware to join one, and the kernel gets no interrupt on the watch.

On a Pixel Watch 3 of 41 mm, the one watch they were tried on, they started the firmware, and its scan found the access point beside the watch on two bands. Like the [touch drivers](touch.md), they were written from the watch's own kernel sources and are also run against a model of its hardware, on Linux and in a virtual machine. The model of the clocks, the pins and the controller starts from what that watch read, and the drivers must name there, figure for figure, the stages they named on the watch up to the chip's number. The model of the chip's inside is not set yet to what the watch read of it, and the model of the firmware's radio was written from the watch's kernel sources before the watch was heard: the watch's firmware differs from it in two small things, told below.

## The hardware

| Part | On the Pixel Watch 3 |
|---|---|
| WiFi chip | Broadcom (now Synaptics) 4381, with Bluetooth beside it on a UART. Its first register reads `0x10214381`: revision 1, package 2 |
| Firmware | The chip has none of its own. It is given one at each start, with the settings of the board and a regulatory table: three files that ship with Wear OS |
| Chip's memory | 1.5 MB, from `0x00740000` on the chip's own bus |
| Bus | SDIO, on the SW5100's second SD controller, registers at `0x04784000` |
| Bus pins | GPIO 79 (clock), GPIO 78 (command), GPIO 74 to 77 (data) |
| Chip pins | GPIO 33 turns the chip on, GPIO 42 wakes it, GPIO 8 is the line it wakes the processor with |
| Clocks | two of the SoC's clock controller (GCC, at `0x01400000`): the controller's bus clock, and its core clock, which is also the card's. Both are off when the kernel starts |
| Power | the chip's 1.8 V comes from a regulator only the SoC's power processor can switch. It is on when the kernel starts |

The chip is a card with two functions. Function 1 is a window on the chip's own bus: three registers say where the window is, and the chip's first register, at `0x18000000`, holds its number. The chip's registers and its memory are both reached through that window. Function 2 carries frames to the firmware and back, once it runs.

On its bus the chip has a table of its blocks: 12 on the watch, at `0x18105000`. The drivers use three of them, the common registers, the processor and the chip's SDIO side.

## The drivers

They are under `src/Drivers`, beside the touch ones, and bind the same way, each to a node the one above it published:

```
synthetic:pixel-watch-3        PixelWatch3Driver   the machine: publishes its devices
  platform:sdhci@4784000       SdhciMsmDriver      the SD controller: clocks, pins, power, the card
    sdio:4784000-02d0:4381     Bcm4381Driver       the chip behind the card: its firmware
```

| Folder | What is in it |
|---|---|
| `Qualcomm/` | The SD controller's two clocks, the SW5100's pins, and the controller itself: a standard SD host controller with Qualcomm's registers beside it |
| `Sdio/` | An SDIO card: found, given its address, selected, then read and written a register at a time or many bytes in a command, in blocks when the card takes them. Also what Cosmos's kit has no word for yet, a card's identity and a match on its maker |
| `Wifi/` | The 4381: its clock, the window on its bus, the table of its blocks, the firmware written and started, the frames that carry a question to it and its answer back, the events it sends of itself, and a scan of the networks around |
| `Bench/` | Models of the clocks, the pins, the controller and the chip, only in a bench build |

What they do, in the order they do it, which is the point: a register of a controller whose bus clock is off stops the machine.

1. **Clocks.** The controller's bus clock is turned on and waited for, the core clock's generator is set to 400 kHz from the crystal, then the core clock is turned on. The block's reset is never pulsed.
2. **Pins.** The chip is held off, and the six pins of the bus are given to the controller, as the watch's own system sets them.
3. **Controller.** Reset, power on the bus, clock to the card. Powering the bus makes the controller ask for the regulators to be switched and wait for an answer. They are not the kernel's to switch, so the answer is always that it is done.
4. **Chip.** GPIO 33 goes high, and the chip is given 200 ms to start.
5. **Card.** The questions the SDIO specification has for a card, then its revision and who made it.
6. **Chip, behind the card.** Function 1 is turned on, the chip's clock is asked for and waited for, and the first register is read through the window.
7. **Speed.** The card says how long a block each of its functions takes, and whether it takes several blocks in one command. The card's clock then goes to the crystal's own 19.2 MHz, and the chip's first register is read again there: at 400 kHz the firmware is some twenty seconds of bits alone.
8. **The chip's blocks.** The table is read: where the processor and the chip's SDIO side are, and where their wrappers are, the registers that reset a block. The processor says how much memory it has.
9. **Firmware.** The processor is halted. The firmware is written at the start of the memory in pieces of 2048 bytes, and its two ends are read back. The settings are written at the end of the memory, under a word that says how long they are. The firmware's first word goes where the processor starts, and the processor is let go.
10. **The firmware's start.** The chip's fast clock is waited for, then the card's second function is turned on and waited for.
11. **Questions.** The firmware is asked its address and its version, the number it keeps of itself is read in the chip's memory, and it is sent the regulatory table.
12. **Radio.** The firmware is told to send a scan's results, beside the events it sends of itself, and its radio is brought up. It says which layout of a scan's order it takes, what it can do and which country it keeps to.
13. **Scan.** One scan of every channel is ordered, for any network, with the firmware's own times. Each network comes back in an event, a packet the firmware sends without being asked, and a last event says the scan is over. An access point heard several times is kept once, as it was heard best.

Nothing waits for an interrupt: the controller is told to raise none, and its status is read until a command is over. The card is talked to on one data line, at 400 kHz until the chip is read and at 19.2 MHz after. During a scan the chip is asked for frames every two milliseconds, for twelve seconds at most.

Data goes through the controller's buffer one block at a time: the controller says the buffer is ready, that is acknowledged, and one block is moved. A first version of that loop moved further blocks without waiting to be told, and the watch lost the first command of several blocks it was ever given.

A lost command does not end the start. The card is asked for up to three times, the chip turned off and on between two. When a command is lost on the firmware's way in, the log says what the controller read of it and the whole is done again with one block a command, then at 400 kHz.

## What the watch read

A diagnostics build writes what the drivers found over the face. On the watch it showed `5 devices bound` (the machine, the touch bus and its controller, the SD controller, the card) and:

```
chip 4381 r1 p2 68
card 02D0:4381 A0FFFF00
cmd 5815 lost 0 wake low
irq 0 inline thr 1
```

```
fw 20.27.12101.18
mac 00:90:4C:C5:15:39
id F2623A84 ram 180000
up 0+214 ms 19200 kHz
```

The chip's number, revision and package; the card's maker and its answer when asked what it is; 5815 commands sent and none lost. Then the firmware: its version, the address it gave, the number it keeps of itself, which is the one its file is named by, and the size of the chip's memory. The last line is how it came up: its fast clock was there at the first look, the card's second function 214 ms later, on a bus at 19.2 MHz. The address is the one the settings file carries, not the watch's own, which nothing reads yet.

Then the radio and what its scan found:

```
scan 2 nets 3134 ms
ev 11 scan 6 bad 1
v3 XV/0 sup no sae yes
pk 12 dr 0 ot 0
```

```
net 1/1 of 2
-54 100 wpa2 (its name)
-60 11 wpa2 (its name)
```

The scan ended by itself after 3134 ms of waiting and kept 2 networks, both the owner's access point: on 5 GHz (channel 100, at -54 dBm) and on 2.4 GHz (channel 11, at -60 dBm), each read as WPA2 with a passphrase, which is what a PC beside the watch reads of them. The second line counts what the firmware sent: 11 events, 6 of them the scan's (five results and its end), and one thing that did not check. The third: the layout of a scan's order the firmware takes (version 3), the country it keeps to with its revision, and whether its list of what it can do names a supplicant of its own (it does not) and WPA3 (it does). The last: 12 frames carried a packet, none was of a kind that is dropped, and none was a packet of the network's.

That PC sees the same access point on a third band, 6 GHz with WPA3, and no other network. The watch did not report it.

The line that starts with `irq` is about the kernel, not the chip: its timer called back 0 times, the kit has no worker and the kernel one thread. It matters for what comes next. The kernel gets no timer interrupt on the watch, whose interrupt controller is a GICv3 with no ITS, and Cosmos 3.0.105's network stack waits for an address halted until an interrupt. The drivers above need none, but the watch cannot ask for an address until Cosmos gets its interrupts there.

## What is not settled

- **A first question that is sometimes lost.** On two of six starts in two days, the controller said nothing of the first question to the card, not even that the card did not answer, with code that found the card on the four others. The cause is not known. The drivers ask up to three times, and it is not known either whether that helps on the watch.
- **The buffer.** The loop that moves one block at a time is what changed between the start that lost the firmware's first piece and the start that loaded it: one start each way. A model whose buffer holds two blocks loses the same command with the first loop, which fits what the watch showed. Nothing read on the watch says its buffer is such.
- **The mask of events.** The firmware's answer about its mask starts with `65` where a version of 1 was expected, and says 26 bytes where the watch's kernel sources give 27. The driver says so (`wl: events' mask reads 65 1A`) and goes on as the watch's own kernel does, which writes the version back itself; the firmware took the mask. `65` is also the first byte of what was sent, so a firmware that leaves that byte alone would read so. That is not proven.
- **A frame with nothing in it.** One frame came with nothing after its header. The watch's own kernel frees such a frame without a word. The drivers count it among the events that do not check (`bad 1`, `scan: 1 did not check (0 bytes)`), and it is no event: that count is wrong by one.
- **6 GHz.** Why the watch did not report the access point's third band was not looked at: the country the firmware keeps to, or a radio that has no 6 GHz.
- **Other networks.** The scan was tried where one access point is heard. An open network, WPA3 alone, a hidden name and the rest are read right on the bench only.

## What is missing

- **Joining a network.** Nothing asks the firmware to join one. The WPA2 handshake of a join is the host's to do: the firmware names no supplicant of its own, and the watch's own system does that handshake too. Settings has no page to pick a network, which needs a keyboard the watch's screens do not have.
- **Interrupts**, for the reason above.
- **The watch's own address.**

## Trying them

**On Linux.** `tests/WifiBench` compiles the files that talk to hardware and runs them against the models, about 1600 checks: the bus coming up from nothing, from what a firmware may leave and from what the watch read, clocks that do not start, a controller that asks nothing, a bus with no chip, cards that answer oddly, commands a card refuses, then a firmware going in and answering, commands lost at each step of its way, buffers of one to three blocks, then a scan of made-up networks of each kind, events and results that do not check, and scans the firmware refuses, gives up or never ends. The firmware there is made up for the bench: no file of Broadcom's is needed.

```bash
cd tests/WifiBench
dotnet run
```

**In a virtual machine.** A bench build has the models in the kernel, in the place of the registers:

```bash
dotnet build -r linux-arm64 -p:WifiBench=true -p:WifiDiagnostics=true -p:CosmosEnableUART=true
```

Started with `Bootloader/trees/wifi-bench.dtb` as its device tree, it runs the two drivers as on the watch, the scan included: the model's firmware reports made-up networks, of which the scan keeps fifteen. The serial log says how each node fared, each stage the drivers named and what the models refused. With `Bootloader/trees/wifi-bench-lost.dtb`, the controller says nothing of the first question once and its buffer holds two blocks. Built with `-p:WifiFirmware=<folder>` as well, the kernel loads the real files into the model. Without it the drivers find the chip and leave it without firmware.

**On a watch.** `-p:WifiDiagnostics=true -p:WifiFirmware=<folder>` makes a kernel for the watch that loads the firmware and writes what the drivers found over the face: above the time, the SD controller or the card when it has no driver, and why; under it the figures above, then the networks found, the strongest first, then the last stages of the start, the last ones first, three a page. It takes the place of the touch drivers' diagnostics, which `-p:TouchDiagnostics=true` shows.

The folder holds `fw_bcmdhd.bin`, `bcmdhd.cal` and `bcmdhd_clm.blob`, as the watch's Wear OS has them under `/vendor/firmware/`. Google's factory image of the same build has them in its `vendor.img`. They are Broadcom's: they are not in this repository, and a kernel built with them carries them.

## Where the facts come from

The registers and their bits were read in the kernel sources Google publishes for the watch (`android-msm-seluna-5.15`) and in the chip's driver there, which are under the GPL. They were read for the facts; no code of theirs is in this repository.
